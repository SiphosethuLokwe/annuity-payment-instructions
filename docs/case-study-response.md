# Case Study Response: Resilient Payment Instruction Service

This page answers the brief section by section. Each answer is short and points to where the detail, the code and the tests are. The full design is in [architecture.md](architecture.md); a plain-language walk-through is in [how-it-works.html](how-it-works.html).

**The one rule the design is built on:**

> A timeout is not a failure. It means *unknown*, and we find out what happened before doing anything else.

## What's in the submission

| The brief asks for | Where |
|---|---|
| Source code | `src/`: .NET 10, Clean Architecture in the TFG project layout |
| Basic instructions for running it | [README.md](../README.md): `cp .env.example .env`, then `docker compose up --build -d` |
| Architecture / design diagram | Below, and [architecture.md](architecture.md) sections 3, 5, 6, 7 |
| Automated tests | `tests/`: **391 tests** (256 unit, 62 integration against real SQL Server, 46 mock Payment Service, 27 gateway), plus `promtool` tests for the alert rules |
| Assumptions | Section 6 below; [architecture.md §15](architecture.md#15-assumptions) |
| How AI was used | [AI-USAGE.md](../AI-USAGE.md), including where I changed or rejected its output |

---

## 1. Solution design

### Component diagram

```mermaid
flowchart LR
    act["Annuity activation system"]
    cons_sys["Consuming systems<br/>(finance, client comms, ops)"]

    subgraph kafka["Kafka (SASL login + ACLs)"]
        tin[["annuities.activated.v1"]]
        tout[["payment-instruction-status.v1<br/>compacted: latest status per instruction"]]
        trej[["payment-instruction-rejections.v1"]]
    end

    subgraph svc["Payment Instruction Service"]
        c["Activation consumer"]
        cr["Instruction creator"]
        s["Instruction submitter"]
        r["Instruction reconciler"]
        o["Outbox publisher"]
        a["Archive job (nightly)"]
        api["Status API (GET)"]
    end

    db[("SQL Server<br/>Inbox · Instructions · Audit · Outbox · Archive")]
    elig["Eligibility (stubbed port)"]
    pay["Payment Service (mock with fault modes)"]
    gw["Gateway (YARP)<br/>token, scope, rate limit"]
    kc["Keycloak (OAuth2)"]
    vault["Vault (secrets)"]

    act --> tin --> c --> db
    cr --> db
    cr --> elig
    s -->|"POST, Idempotency-Key = P-12345"| pay
    r -->|"GET /payments/P-12345"| pay
    s --> db
    r --> db
    o --> db
    o --> tout --> cons_sys
    o --> trej --> act
    a --> db
    cons_sys -->|"GET + token"| gw --> api --> db
    svc -.-> kc
    svc -.-> vault
```

### Service boundaries
- **This service owns the payment instruction and its lifecycle, and nothing else.** Annuity data belongs to the annuity domain: we only ask whether an annuity is eligible. Executing payments belongs to the Payment Service.
- **Other systems never read our tables.** They get statuses pushed on a Kafka topic, or pull them through the status API.
- **Inside the service, each job is a separate class behind an interface:** the consumer, four workers, the archive job and the API. For the prototype they run in one process. They can be split into separate deployments without code changes, because the row locking already allows several workers.

### API and interface design
| Interface | Shape | Why |
|---|---|---|
| **In:** `annuities.activated.v1` (Kafka) | The brief's JSON, plus `eventId`, `eventType`, `schemaVersion`, `occurredAt`. Keyed by `annuityId`. | "Once an annuity has been activated" is an event. A topic gives replay, ordering per annuity and decoupling. There's deliberately **no POST**, so there's exactly one way in. |
| **Out:** `payment-instruction-status.v1` (compacted) | `instructionId`, `reference`, `annuityId`, `status`, `previousStatus`, `statusVersion`, `occurredAt` | Push to every consumer. Compaction keeps at least the latest status per instruction, and `statusVersion` lets a consumer discard old events. |
| **Out:** `payment-instruction-rejections.v1` | `sourceEventId`, `annuityId`, `reasonCode`, `reason` | Tells the activation system why an activation didn't become an instruction. |
| **Status API** (through the gateway) | `GET /api/v1/payment-instructions/{id}`, `?annuityId=`, `/{id}/history` | Pull access and operational lookup. JWT with scope `payment-instructions.read`; errors as RFC 7807 `ProblemDetails`. |
| **Payment Service** (outgoing) | `POST /payments` with `Idempotency-Key: P-12345`; `GET /payments/{reference}` | The idempotency key and the status lookup are what make the timeout case safe (assumption A1). |

### Data model (SQL Server)
| Table | Purpose | Key rules |
|---|---|---|
| `InboxMessage` | Every activation, saved **before** the Kafka offset is stored | Unique `EventId`; unique `(Topic, Partition, Offset)`; states Received / Processed / Failed |
| `RejectedInboxMessage` | Dead-letter store: rejected activations, with payload and reason | Same unique keys, so a redelivered rejected message is still recognised as a duplicate |
| `PaymentInstruction` | One row per instruction: status, attempts, lease, next attempt time, external id | Unique `Reference`; unique `SourceEventId`; **at most one active instruction per annuity** (a filtered unique index); `RowVersion` |
| `PaymentInstructionAudit` | Append-only history: from, to, who, when, why, trace id | Unique `(PaymentInstructionId, StatusVersion)` |
| `PaymentInstructionStatusCheck` | Append-only: every inconclusive status check (attempt, outcome code, who, when, trace id). These change no status, so they have no audit row | Written in the same save as the new attempt count |
| `OutboxMessage` | Events waiting to be published | `ISJSON` check; written in the same transaction as the status change |
| `archive.*` | Finished inbox, rejected and outbox rows, moved nightly | Keeps the working tables small |
| Status lookup tables | `TINYINT` ids with names, and views for SSMS | Foreign keys, so a status value can't be invalid |

### Integration pattern
**Inbox → state machine → transactional outbox**, with **reconciliation** for unknown outcomes:
1. **Consume:** save to the inbox, then store the Kafka offset. A crash in between means Kafka redelivers, and the unique index absorbs the duplicate.
2. **Create:** validate (FluentValidation) and check eligibility. Then, in one transaction: insert the instruction (`Pending`, reference `P-12345`), the audit row and the outbox event, and mark the inbox row `Processed`. A rejection moves the message to `RejectedInboxMessage` in the same save as its rejection event.
3. **Submit:** claim due rows (`UPDLOCK, READPAST`), set them to `Submitting` with a 30 s lease, and commit. The batch is sent one at a time, so just before each call the lease is renewed and saved; only then call the Payment Service, with the reference as the idempotency key.
4. **Reconcile:** for `Unknown` rows and expired leases, ask the Payment Service what happened. Act on the answer, never on a guess.
5. **Publish:** the outbox publisher sends saved events to Kafka in order, then marks them published. Only one replica publishes at a time (a SQL Server application lock held by the publishing transaction), so events for one instruction can't overtake each other.

### How state is managed
One state machine in the domain model (`PaymentInstruction`):

`Pending → Submitting → Succeeded | Failed | Pending (transient) | Unknown (timeout) | ManualReview (limit reached)`

`Unknown` then becomes `Succeeded`, `Failed`, `Pending` (the Payment Service never received it) or `ManualReview`.

- Invalid transitions throw. `Succeeded` and `Failed` are final.
- Every transition increments `StatusVersion` and writes an audit row and an outbox event **in the same `SaveChanges`**. The status, its history and its event can't disagree.
- `RowVersion` (optimistic concurrency) stops two processes overwriting each other's update.
- The lease (`LeaseExpiresAtUtc`) covers the slow HTTP call after the claim commits. It is renewed and saved just before each call, so instruction 20 in a slow batch still has a full lease when it is sent. If the reconciler took the row meanwhile, that save fails on `RowVersion` and the instruction is not sent. If the worker dies mid-call, the lease expires and reconciliation takes over. It never resends blindly.

### Retries, timeouts and failures
| What happens | What the service does |
|---|---|
| `2xx` accepted | `Succeeded`; store the external payment id |
| `4xx` business rejection | `Failed` (final); store the reason code |
| `503`, 429, 408, 401/403, token unavailable, circuit open | `Pending` again with backoff (`min(2^n × 10 s, 15 min)` + 20% jitter). These mean the request was not processed. |
| **Timeout, dropped connection, 409 key reused, unreadable answer, `500`/`502`/`504` (any 5xx but 503), success without a payment id** | **`Unknown`**: reconcile; never assume. A 504 from a proxy or a 500 after the commit can follow a payment that went through. |
| Worker crashes mid-call | Lease expires → `Unknown` → reconcile |
| Eligibility service down | The inbox row stays `Received` with backoff; after 5 attempts it's `Failed`, with an alert |
| Any limit reached (5 submissions, 10 status checks) | `ManualReview` and an alert. **No endless retries.** |
| Operator resolves `ManualReview` | `POST /api/v1/payment-instructions/{id}/review` (scope `payment-instructions.review`): `Resend` → `Pending` with fresh attempts, `MarkSucceeded` with the provider's payment id, or `Cancel`. Audited with the operator and reason. |

The HTTP pipeline (Polly) has a 5 s attempt timeout and a circuit breaker, and **no in-process retry on `POST`**. A retried POST would hide an unknown outcome, so retries happen at the workflow level, after the state is recorded.

---

## 2. Working code

| Minimum asked for | Where it is | Proved by |
|---|---|---|
| Creation of a payment instruction | `CreateInstructionFromInboxHandler`, `PaymentInstruction.Create` | `CreateInstructionFromInboxHandlerTests`; `SameActivationConsumedTwice_CreatesOneInstruction` |
| Validation | `Application.Validators` (FluentValidation): formats, amount > 0 with 2 decimals, frequency, day 1–28 | Validator tests; malformed and invalid messages end up in `RejectedInboxMessage` |
| Persistence | `Infrastructure.Persistence`: EF Core 10, migrations, SQL Server | 49 integration tests on a real SQL Server container (Testcontainers) |
| Interaction with a mock Payment Service | `Application.Thirdparty.PaymentApi` client; `src/MockPaymentService` with fault modes (`success`, `reject`, `unavailable`, `slow`, `process-then-timeout`, `status-unavailable`, `cancel-unavailable`, `cancel-refused`), and a cancel endpoint | 46 mock tests; end-to-end tests against the real mock |
| Payment status handling | The state machine in `Domain.Entities/PaymentInstruction.cs`; `SubmitDueInstructionsHandler`, `ReconcileInstructionsHandler` | Unit tests on every transition |
| Failure handling | Outcome classification, backoff, limits, lease, circuit breaker | `PaymentServiceAlwaysUnavailable_StopsAtTheLimitInManualReview`, `ReconcileDueAsync_SubmittingWithExpiredLease_TreatsItAsUnknownAndChecks` |
| Automated tests | `tests/` mirrors `src/` | `dotnet test`: 391 passing |

**On Java/Spring Boot:** I used .NET 10 because it's what I build and support in production, so I can defend every line. The patterns are framework-independent: [architecture.md §13](architecture.md#13-technology-choices) maps each choice to its Spring equivalent (Spring Kafka, Resilience4j, Spring Data JPA, Flyway, Spring Cloud Gateway, Micrometer).

---

## 3. The P-12345 problem

> We send P-12345 for R18,500. The Payment Service processes it, but our request times out. We don't know whether the client was paid.

**What happens, step by step:**
1. P-12345 was committed as `Pending` before any call, so it can't be lost.
2. The instruction submitter claims it: `Submitting`, attempt 1, lease until now + 30 s. This is committed before the call.
3. `POST /payments`, `Idempotency-Key: P-12345`. The Payment Service pays, and the response is lost.
4. The client sees a timeout and classifies it as **`Unknown`**, not `Failed`, and **does not resend**.
5. The instruction reconciler calls `GET /payments/P-12345`. The answer is `Succeeded`, so the instruction becomes **`Succeeded`**. One audit row and one outbox event are written for each step.
6. Consumers receive `Unknown`, then `Succeeded`, in order, with `statusVersion` 3 and 4.

If the status check says the Payment Service **never received it**, the instruction goes back to `Pending` and is resent **with the same reference**. If the first request turns up after all, the Payment Service sees the same key and returns the original result instead of paying again.

| Risk | How it's prevented |
|---|---|
| **Duplicate payment** | (1) One reference per instruction, used as the idempotency key on every attempt. (2) After a timeout we check before resending. (3) Unique indexes: one instruction per activation, one active instruction per annuity. (4) `UPDLOCK, READPAST` claims and `RowVersion`: two workers can never send the same instruction. |
| **Lost payment** | Inbox before offset; instruction committed before the call; an expired lease is picked up by reconciliation; status events go through the outbox, so a saved change is always published. |
| **Inconsistent state** | One state machine, with invalid transitions rejected. Status, audit row and event are written in one transaction. Optimistic concurrency on `RowVersion`. |
| **Endless retries** | Attempt counters on the row, capped backoff with jitter, a circuit breaker, then `ManualReview` and an alert. |

**Demonstrated by tests:**
- `P12345_ProcessedButTimedOut_IsCheckedNotResentAndEndsSucceededWithExactlyOnePayment` (end to end, real SQL Server and mock): it asserts statuses `Pending → Submitting → Unknown → Succeeded`, `SubmissionAttempts = 1`, and that the mock received **one request with one execution**.
- `TimedOutAndNeverReceived_IsResentWithTheSameReferenceAndPaidOnce`: a resend with the same reference still produces one execution.
- `LockDueForSubmissionAsync_TwoWorkersAtOnce_NeverLockTheSameInstruction`, `Submit_ConcurrentRequestsWithSameKey_ExecutesExactlyOnce`.

**Live:** `scripts/mock-behaviour.sh process-then-timeout`, publish an activation, then `scripts/show-data.sh`. Within about 10 s the instruction is `Succeeded`, and `scripts/mock-behaviour.sh payments` shows one execution.

**What this depends on (A1):** the Payment Service honours an idempotency key and offers a status lookup by our reference. If a real provider doesn't, `Unknown` instructions are held, not resent, and resolved against its settlement report, by a person if necessary. The design still never guesses.

---

## 4. Production readiness

| Concern | What's built |
|---|---|
| **Logging** | Serilog, structured JSON to stdout. Each line carries the trace id, `EventId` or `InstructionReference`, status, attempt and deploy version. No names, bank details, or amounts combined with client ids. |
| **Metrics** | Prometheus at `/metrics` (internal only): `instructions_by_status`, `submissions_total{outcome}`, `reconciliations_total{outcome}` (including `lease_expired`), `oldest_unknown_age_seconds`, `manual_review_total`, `payment_service_request_duration_seconds`, `circuit_breaker_open`, `outbox_oldest_unpublished_age_seconds`, `worker_failures_total{worker}`, `archive_last_success_timestamp_seconds`, inbox counters. Every failure series starts at 0, so alerts work from the first failure. |
| **Tracing** | OpenTelemetry for ASP.NET Core, HttpClient and SqlClient, with a span per worker run and one per instruction step. The activation's W3C `traceparent` header is kept on the inbox row and the instruction, and creation, submission and reconciliation each run under it, so **one instruction has one trace id from activation to final status**. That trace id is on every audit and status-check row, and status events carry `traceparent` on to consumers (Jaeger locally). |
| **Alerting** | 8 Prometheus rules in `monitoring/`, each tested with `promtool`: instruction in `ManualReview`; oldest `Unknown` > 15 min; submission failure rate > 20%; circuit open > 5 min; outbox backlog > 5 min; activations rejected or failed; archive not run in 26 h; a worker failing repeatedly. Each alert says where to look. |
| **Health** | `/health/live` (process up) and `/health/ready` (SQL Server and Kafka reachable). Used by Compose health checks, and by Kubernetes probes in production. |
| **Sensitive information** | No secret in code, config or images: Vault, with one token and policy per application. OAuth2 client credentials (Keycloak). Gateway plus re-validation in the service. Kafka SASL users with least-privilege ACLs (only the activation system can publish activations). The app's database login can only read and write data. `BankAccountId` is a reference, never an account number. Tokens are never logged. |

### What I need at 02:00, without exposing client data
1. **What's affected:** references and statuses: `instructions_by_status`, the `ManualReview` list, rejected activations.
2. **Since when:** the audit history with timestamps, and the alert's start time.
3. **What the Payment Service did:** HTTP status codes, latency, error codes, circuit-breaker state.
4. **What we did:** attempt counts, next attempt time, last error code, every inconclusive status check (`vw_PaymentInstructionStatusCheck`), and the whole trace of the instruction, from the trace id on any of its audit rows.
5. **What came in:** the original activation message, untouched, in the inbox, the rejected table or the archive.
6. **What changed:** the deploy version (on every log line) and configuration.

All of these are identified by **references**: P-12345, ANN-100245, event ids, trace ids. They're enough to find and fix the problem, and they mean nothing outside our systems. Personal data stays in the owning systems, behind their own access control.

---

## 5. Engineering judgement

### What I deliberately simplified
- The consumer, workers and API run in one process (one container).
- Eligibility is a stub with fixed annuities (active, suspended, unknown). The mock Payment Service keeps payments in memory.
- Vault runs in dev mode. Plain HTTP and SASL/PLAIN inside the Docker network. Keycloak is imported from a file.
- Workers poll the database (every second) instead of receiving Payment Service callbacks.
- One Kafka broker with replication factor 1, and no schema registry.

### What I would change before production
- **Security hardening:** TLS everywhere (`SASL_SSL` with SCRAM or OAUTHBEARER for Kafka, mTLS between services), Vault HA with Kubernetes auth and secret rotation, and the organisation's identity provider.
- **A real eligibility integration,** with a contract test against the annuity team's API.
- **An operator screen** on top of the review endpoint (today it is `scripts/review.sh` or a raw `POST`), with four-eyes approval for `MarkSucceeded` and `Resend`, and a way to act on `Failed` rows too.
- **A daily reconciliation against the Payment Service's settlement report,** as a second safety net independent of the status API.
- **A schema registry** for the events, and a CI pipeline (build, tests, `promtool`, image scan) before any deployment.
- **Load and chaos testing:** kill workers mid-call, and slow the database.

### Technical debt in the prototype
- **No CI pipeline.** The tests run locally; the integration suite takes about 9 minutes.
- **Polling.** Each worker queries the database every second whether or not there's work. The filtered indexes keep this cheap, but it's load that grows with replicas.
- **Eligibility is checked only when the instruction is created,** not again before each submission. An annuity suspended between creation and submission would still be submitted.
- **No amendments** (assumption A3). A correction is cancel (`POST /{id}/cancel`) and then a new activation. A Succeeded instruction is cancelled at the Payment Service first; that cancel call is an assumption about the provider, like A1.
- **`paymentDay` is limited to 1–28** instead of a proper business-day rule.
- **The status gauge** counts rows on a timer. That's fine now; at volume it should come from a summary table or the events.
- **Local Kafka shortcuts:** `SASL_PLAINTEXT`, and an anonymous super user on the controller listener, which isn't published.

### If usage increased tenfold, in order
1. **Split the workers into their own deployment and scale them out.** The `UPDLOCK, READPAST` claims already allow many workers without double-sending; tune the batch size and polling interval.
2. **More partitions** on `annuities.activated.v1` and more consumer instances, since order only matters per annuity, which is the key.
3. **Database:** partition the inbox and outbox monthly (the archive becomes a partition switch); add a read replica for the status API.
4. **Payment Service callbacks (webhooks)** instead of polling, if the provider offers them, with reconciliation kept as the safety net.
5. **Cache the eligibility answer** briefly if the annuity service becomes the bottleneck.

---

## 6. Assumptions

| # | Assumption |
|---|---|
| A1 | The Payment Service accepts an idempotency key and offers a status lookup by our reference. The mock implements both. |
| A2 | An instruction is a **standing instruction** for an annuity. Executing each month's payment is the Payment Service's job. |
| A3 | At most one active instruction per annuity; changes mean cancel (at the Payment Service too, if it was accepted) and create. |
| A4 | `paymentDay` is 1–28 so it exists in every month. |
| A5 | Eligibility belongs to the annuity domain; it's stubbed here. |
| A6 | `bankAccountId` is a reference; we never see account numbers. |
| A7 | Currency is ZAR. |
| A8 | The activation arrives as an `AnnuityActivated` event with a unique `eventId`. The brief says "a request similar to", and an event fits "once an annuity has been activated". |
| A9 | Audit records follow the organisation's retention policy; the prototype keeps them all. |
| A10 | Consumers and the Payment Service are registered OAuth2 clients. A real provider would more likely require mTLS and its own credentials. |

---

## 7. Presentation plan

**Solution walkthrough (10–15 min)**
1. The problem and the one rule: a timeout means unknown (1 min).
2. Component diagram: event in, inbox, workers, outbox, status out; the service boundary (3 min).
3. The state machine and the data model: what the database itself enforces (3 min).
4. The P-12345 sequence and the four-risk table (4 min).
5. Security and production readiness: what I'd look at at 02:00 (2 min).
6. Judgement: simplifications, debt, the tenfold plan (2 min).

**Code demo (10–15 min)**
1. `scripts/reset-data.sh -y`, then publish a normal activation and watch `Pending → Submitting → Succeeded` in `show-data.sh` and on the status topic.
2. **P-12345:** `mock-behaviour.sh process-then-timeout`, publish, and watch it go through `Unknown` to `Succeeded`. The mock shows **one** execution.
3. `unavailable 10`: backoff, then `ManualReview`, and the alert in Prometheus.
4. A duplicate event (one instruction), a malformed message (dead-letter table), a suspended annuity (rejection event).
5. Security: a call without a token gets `401` at the gateway; a Kafka ACL denial.
6. Code tour: `PaymentInstruction` (state machine), `SubmitDueInstructionsHandler` (claim, then call), `PaymentServiceClient` (outcome classification), and the end-to-end P-12345 test.
