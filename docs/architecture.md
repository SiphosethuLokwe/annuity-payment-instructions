# Annuity Payment Instruction Service: Architecture

| | |
|---|---|
| Status | **Agreed and implemented**, version 2 (Kafka in, inbox, archiving, status lookup tables) |
| Date | 2026-11-26 |
| Scope | A representative Payment Instruction service for a Life Annuities platform (interview case study) |

> **Confidential:** this design answers a case study provided for one selection process. Keep the repository private, and don't publish or reuse the content outside that process.

**What changed in version 2:** the activation request now **arrives on Kafka** and is saved to an **inbox** table before anything else happens (it used to be a `POST` through the gateway). The outbox is explained step by step. **Archiving** keeps the inbox and outbox lean. Every status is a small number backed by a **lookup table**.

---

## Start here: the whole flow in plain language

This section follows one payment instruction from the moment an annuity is activated to the moment every interested system knows it has been paid. Each step says **what happens** and **why**. The numbered sections after it go into detail.

### The picture
```mermaid
flowchart TD
    s0["0. Every app starts up and reads its secrets from Vault"]
    s1["1. Annuity activated: the activation system publishes<br/>an AnnuityActivated message to Kafka"]
    s2{"2. Consumer: seen this message before?"}
    dup["Ignore it. Nothing new is created"]
    s2b["Save the full message in the INBOX (Received),<br/>then tell Kafka it's done"]
    s3{"3. Instruction creator: message valid?<br/>Annuity eligible? No active instruction already?"}
    rej["Row moves from the inbox to RejectedInboxMessage + reason.<br/>Rejection event goes to the outbox"]
    s4["4. ONE transaction: instruction P-12345 = Pending,<br/>audit row, outbox event, inbox row Processed"]
    s5["5. Instruction submitter locks the row,<br/>marks it Submitting, gets its own token"]
    s6{"6. POST to Payment Service<br/>with Idempotency-Key P-12345. Result?"}
    ok["Succeeded"]
    fail["Failed: rejected, no retry"]
    retry{"Temporary error.<br/>Attempts left?"}
    wait["Back to Pending,<br/>wait longer each time"]
    unknown["7. TIMEOUT: Unknown.<br/>Do NOT resend"]
    s8{"8. Instruction reconciler asks:<br/>GET /payments/P-12345"}
    resend["Never received: back to Pending,<br/>safe to resend with the same key"]
    manual["ManualReview + alert:<br/>a person decides"]
    s9["9. Outbox publisher sends every status change<br/>to the Kafka status topic. Consumers update"]
    s10["10. Nightly archive job moves finished<br/>inbox and outbox rows to the archive"]

    s0 --> s1 --> s2
    s2 -- yes --> dup
    s2 -- no --> s2b --> s3
    s3 -- no --> rej
    s3 -- yes --> s4 --> s5 --> s6
    s6 -- success --> ok
    s6 -- business rejection --> fail
    s6 -- 503 or refused --> retry
    retry -- yes --> wait --> s5
    retry -- no --> manual
    s6 -- timeout --> unknown --> s8
    s8 -- paid --> ok
    s8 -- rejected --> fail
    s8 -- never received --> resend --> s5
    s8 -- still cannot tell, too many tries --> manual
    ok --> s9
    fail --> s9
    manual --> s9
    rej --> s9
    s9 --> s10
```

### Step by step

**0. Start-up: every application reads its secrets from Vault.**
- *What:* the Payment Instruction Service, the gateway, the migration job and the mock Payment Service read their client ID, client secret and database/Kafka passwords from Vault at a known path (for example `secret/payment-instruction-service`).
- *Why:* no password sits in code, config files or Docker images. If one leaks, it's changed in one place, and each app can only read its own secrets.

**1. The annuity is activated, and a message goes onto Kafka.**
- *What:* the activation system publishes an `AnnuityActivated` message to the topic `annuities.activated.v1`. It carries the request from the brief (`annuityId`, `clientId`, `paymentAmount`, `paymentFrequency`, `paymentDay`, `bankAccountId`) plus a unique `eventId`. It logs in to Kafka with its own credentials, and Kafka only lets it **write** to that topic.
- *Why Kafka:* activation is an event, something that has happened. The activation system doesn't need to know we exist, and **if our service is down nothing is lost**: messages wait on the topic until we're back.

**2. Our consumer saves the full message in the inbox, then tells Kafka it's done.**
- *What:* the consumer reads the message and saves it, untouched, in the `InboxMessage` table with status `Received`. **Only after the row is saved** does it tell Kafka "done" (it stores the offset). If the same message was already saved, the database's unique index refuses the second copy and the consumer just moves on.
- *Why save first:* if the service crashes before saving, Kafka delivers the message again, so nothing is lost. *Why the unique index:* Kafka can deliver a message twice, and the activation system can publish twice. **One activation must only ever become one instruction.** *Why keep the consumer this simple:* it's fast and almost never fails. All the business rules happen in the next step, where they can be retried.

**3. The instruction creator checks the message.**
- *What:* a background job picks up `Received` inbox rows, oldest first. For each one it checks:
  - **valid?** Every field present and well-formed; amount positive with at most 2 decimals; frequency known; payment day 1–28.
  - **eligible?** The annuity domain says `ANN-100245` is active and payable.
  - **not already set up?** The annuity has no other active instruction.
  If any check fails, the message is rejected: in one save it moves out of the inbox into `RejectedInboxMessage` (original payload + reason), and a rejection event goes to the outbox so the activation side finds out. The inbox therefore only holds work in progress and recently processed rows. If the eligibility check can't be reached, the row stays `Received` and is retried later, up to a limit.
- *Why:* never set up payments from bad data, for a suspended or unknown annuity, or twice for the same annuity.

**4. Everything is saved in one transaction, before anything is sent anywhere.**
- *What:* in a single database transaction: the **payment instruction** with reference `P-12345` and status `Pending`; an **audit** row ("created from event 7c1e…"); an **outbox** event ("P-12345 is Pending"); and the **inbox** row marked `Processed`.
- *Why:* all four are saved or none are, so the data can never half-exist. If the service crashes a second later, the instruction is safely stored and will be picked up.

**5. The instruction submitter picks the instruction up.**
- *What:* a background worker looks for `Pending` instructions that are due. It **locks** the row so no other worker can take it, marks it `Submitting`, sets a short **lease** (a deadline), adds one to the attempt count, and gets its own token from Keycloak (scope `payments.submit`).
- *Why the lock:* with several copies of the service running, two workers must never send the same instruction. *Why the lease:* if the service crashes mid-call, the expired lease shows later that this instruction's outcome is uncertain.

**6. The worker sends the instruction to the Payment Service, with `P-12345` as the idempotency key.**
- *What:* `POST /payments` with the token and `Idempotency-Key: P-12345`. **The same key is used on every attempt, forever.**
- *Why:* this is the main protection against paying twice. If the Payment Service receives `P-12345` a second time, it recognises the key and returns the first result instead of paying again.
- *Then one of four things happens:*
  - **It succeeds** → `Succeeded`, and we store the Payment Service's payment ID.
  - **It's rejected** (for example an invalid bank reference) → `Failed`. No retry: the same request would be rejected again.
  - **The service is down or returns a server error** → back to `Pending`, waiting longer each time (10 s, 20 s, 40 s… with some randomness so retries don't all arrive at once). After 5 attempts → `ManualReview` + alert. *Why:* temporary problems usually fix themselves, but we must never retry forever.
  - **It times out** → step 7.

**7. Timeout: the status becomes `Unknown`, and nothing is resent.**
- *What:* this is the P-12345 case. The Payment Service may have paid the client and we just didn't hear back. The worker records `Unknown` and schedules a check.
- *Why:* treating a timeout as a failure and resending could pay twice; giving up could mean never paying. `Unknown` is the honest state: **find out before acting**.

**8. The instruction reconciler finds out what really happened.**
- *What:* another worker takes `Unknown` instructions (and any `Submitting` ones whose lease ran out after a crash) and asks `GET /payments/P-12345`:
  - **"Paid"** → `Succeeded`. No second payment was ever sent.
  - **"Rejected"** → `Failed`.
  - **"Never received"** → back to `Pending`, and it's sent again in step 6 **with the same key**, so even if the earlier attempt turns up late, the client is paid once.
  - **Can't reach the Payment Service** → try again later with growing waits. After 10 tries → `ManualReview` + alert.
- *Why:* it turns "we don't know" into a known answer safely, and the limit means it can't loop forever.

**9. Every status change is published so other systems know the latest status.**
- *What:* every status change is saved together with an outbox event, in one transaction. The outbox publisher sends those events, oldest first, to the topic `annuities.payment-instruction-status.v1`, keyed by the instruction ID. Client communications, finance and the operations dashboard each read the topic. They can also ask the API (`GET /api/v1/payment-instructions/{id}` through the gateway) at any time.
- *Why:* the status and its event are saved together, so the database and Kafka can never disagree (section 9 explains the outbox in full).

**10. Every night, finished rows are archived.**
- *What:* a job moves inbox and outbox rows that are finished and older than their retention period into archive tables, in small batches.
- *Why:* the tables the workers read stay small and fast, and the history is still kept for audit (section 10).

**Throughout: everything is recorded and watched.**
- Every change has an audit row (who, when, from, to, why, trace ID). Logs, metrics and traces use the reference `P-12345`, never the client's name or bank details. Alerts fire for `ManualReview`, instructions stuck in `Unknown`, a rising failure rate, an open circuit breaker, a growing outbox backlog, rejected inbox messages, a stalled archive job, or a spike in rejected tokens.

### The four guarantees, in one line each
| Risk | Why it can't happen |
|---|---|
| **Paying twice** | One activation creates one instruction (unique `eventId` in the inbox, one active instruction per annuity). The same reference is the idempotency key on every attempt, and after a timeout we **ask before resending**. |
| **Never paying (lost payment)** | The message is saved in the inbox before Kafka is told it's done; the instruction is saved before anything is sent; a crash leaves it `Pending` or `Unknown`, which a worker always picks up. |
| **Inconsistent state** | Status, audit row and outbox event are saved in one transaction; one worker at a time per instruction; only valid status changes are allowed. |
| **Retrying forever** | Every retry is counted and limited. After the limit: `ManualReview` and an alert, so a person decides. |

### Words used on this page
| Term | Meaning |
|---|---|
| **Inbox** | A table where each incoming message is saved, untouched, before it's processed. It stops duplicates and means nothing is lost if we crash. |
| **Outbox** | A table where outgoing events are saved in the same transaction as the change they describe, then published by a separate job. |
| **Offset** | Kafka's bookmark: how far a consumer has read. We store it only after the message is safely in the inbox. |
| **Idempotency key** | A unique ID sent with a request so that if it arrives twice, it's only acted on once. |
| **Lease** | A deadline set when a worker takes an instruction; if it passes with no update, the worker is assumed to have crashed. |
| **Reconciliation** | Asking the Payment Service what actually happened, to resolve an `Unknown` status. |
| **Compacted topic** | A Kafka topic that keeps at least the latest message per key, so it always holds the current status of every instruction. |
| **Client credentials** | The OAuth2 way for an application (not a person) to get a token with its own ID and secret. |

---

## 1. The problem in one paragraph

Once an annuity is activated, the platform must set up a payment instruction for the client and submit it to an external Payment Service. That service is unreliable: it can succeed, fail, be unavailable, or **process the instruction and then time out before we get the answer**. Paying a client twice is a serious financial incident, and so is never paying them. The design is built around one rule:

> **A timeout is not a failure. It means "unknown", and we find out what happened before doing anything else.**

### Where each requirement is met

| # | The service must… | Where | Section |
|---|---|---|---|
| 1 | Validate the request | Instruction creator, FluentValidation on the inbox payload | 4, 7.1 |
| 2 | Confirm the annuity is eligible | Instruction creator → Annuity Eligibility port (stubbed) | 3, 7.1 |
| 3 | Create a payment instruction | One SQL transaction: instruction + audit + outbox event + inbox row `Processed` | 5, 7.1 |
| 4 | Submit it to the external Payment Service | Instruction submitter, our reference as the idempotency key | 7.2 |
| 5 | Track the status | State machine on the instruction row; instruction reconciler resolves `Unknown` | 6, 7.2 |
| 6 | Process success or failure responses | Response table: succeeded, rejected, transient, timeout | 7.3 |
| 7 | **Make the latest status available to other systems** | **Outbox publisher → compacted Kafka topic (push) + `GET` via the gateway (pull)** | **9** |
| 8 | Keep enough for audit and investigation | Inbox keeps the original message; append-only audit table (who, when, from, to, why, trace id); archive tables; logs, metrics, traces | 5, 10, 12 |

---

## 2. Design principles

1. **Save first, then act.** The incoming message is saved in the inbox before Kafka is told it's done, and the instruction is saved before any external call. A crash can't lose either.
2. **One identity end to end.** One activation (`eventId`) creates one instruction with one reference (`P-12345`). That reference is the idempotency key on every call to the Payment Service, so resending can never create a second payment.
3. **Explicit state machine.** Every status change goes through the domain model and is recorded in the audit table. Invalid changes are rejected.
4. **Bounded retries.** Every retry has a limit, a backoff and a final state. When the system can't decide safely, a person does (`ManualReview` + alert).
5. **The database enforces the rules that matter:** unique indexes for duplicates, foreign keys to status lookup tables, row versions for concurrent updates.
6. **Lean working tables.** Workers read only unfinished rows through filtered indexes, and finished rows are archived on a schedule.
7. **Observable by design.** Logs, metrics, traces and health checks are part of the build, and contain references, never client personal data.
8. **No call is trusted because of where it comes from.** Every caller proves who it is: Kafka clients with their own login and ACLs, HTTP callers with a token from the identity provider. Credentials live in Vault (section 11).

---

## 3. Components

```mermaid
flowchart LR
    activation["Annuity activation system<br/>(publishes AnnuityActivated)"]
    consumers["Consuming systems<br/>(client comms, finance, ops)"]

    subgraph trust["Security services"]
        idp["Identity provider<br/>Keycloak (OAuth2)"]
        vault["HashiCorp Vault<br/>client secrets, DB + Kafka credentials"]
    end

    subgraph kafka["Kafka (SASL login + ACLs)"]
        tin[["annuities.activated.v1"]]
        tout[["annuities.payment-instruction-status.v1<br/>compacted, latest status per instruction"]]
        trej[["annuities.payment-instruction-rejections.v1"]]
    end

    gw["API Gateway (YARP)<br/>validates token, scope, rate limit"]

    subgraph svc["Payment Instruction Service (.NET 10)"]
        cons["Activation consumer"]
        creator["Instruction creator"]
        submit["Instruction submitter"]
        recon["Instruction reconciler"]
        outboxw["Outbox publisher"]
        arch["Archive job (nightly)"]
        api["Status API<br/>GET /api/v1/payment-instructions"]
        tok["Token client<br/>(cached, refreshed early)"]
    end

    elig["Annuity Eligibility<br/>(stubbed port)"]
    db[("SQL Server<br/>Inbox, Instructions, Audit, Outbox,<br/>archive schema")]
    pay["Mock Payment Service<br/>(fault modes, validates token)"]

    activation -->|"1. publish"| tin
    tin -->|"2. consume"| cons
    cons -->|"save to Inbox, then store offset"| db
    creator -->|"3. read Received rows"| db
    creator --> elig
    creator -->|"4. one transaction"| db
    submit -->|"5. claim due rows<br/>UPDLOCK, READPAST"| db
    submit -->|"6. POST /payments + Bearer<br/>Idempotency-Key = P-12345"| pay
    recon -->|"8. GET /payments/P-12345 + Bearer"| pay
    recon --> db
    tok -->|"client credentials"| idp
    svc -.->|"secrets at startup"| vault
    outboxw -->|"read unsent rows"| db
    outboxw -->|"9. publish"| tout
    outboxw -->|"9. publish"| trej
    arch -->|"10. move finished rows"| db
    tout -->|"status events (push)"| consumers
    trej -->|"rejections"| activation
    consumers -->|"GET status + Bearer (pull)"| gw
    gw -->|"only if token valid"| api
    api --> db
```

| Component | Responsibility | Why it's separate |
|---|---|---|
| **Activation consumer** | Reads `annuities.activated.v1`, saves each message to the inbox, then stores the offset | Fast and simple; it only saves, so it almost never fails and never blocks the partition |
| **Instruction creator** | Validates the inbox payload, checks eligibility, creates the instruction | Business rules in one place, retryable without re-reading Kafka |
| **Instruction submitter** | Sends due instructions to the Payment Service, records the result | The slow, risky call runs in the background with a recorded state |
| **Instruction reconciler** | Resolves `Unknown` instructions by asking the Payment Service | Turns "we don't know" into a known state, safely |
| **Outbox publisher** | Publishes status-change and rejection events to Kafka | Events are saved with the change, so none is lost or published for a change that rolled back |
| **Archive job** | Moves finished inbox and outbox rows to archive tables, nightly | Keeps the working tables lean without losing history |
| **Status API** | `GET` status and history for consumers and operations | Pull access, through the gateway |
| **Annuity Eligibility (port)** | "Is this annuity active and payable?" | Owned by another team in reality; stubbed behind an interface |
| **Mock Payment Service** | Stands in for the external service, with switchable faults; rejects calls without a valid token | Lets us demonstrate every failure, including "processed, then timed out" |
| **API Gateway (YARP)** | Single entry point for HTTP: validates the token (issuer, audience, expiry, scope), rate-limits, forwards | Callers never reach the service directly |
| **Identity provider (Keycloak)** | Issues OAuth2 client-credentials tokens | Every application has its own identity and only the scopes it needs |
| **HashiCorp Vault** | Holds client secrets, the database and Kafka credentials at known paths | No secret in code, config files, images or Compose files |

**Service boundary:** the Payment Instruction service owns the instruction and its lifecycle, and nothing else. Annuity data belongs to the annuity domain (we only ask about eligibility) and payment execution belongs to the Payment Service. Other systems learn about statuses from the Kafka topic or the API; they never read our tables.

For the prototype the consumer, workers and API run in **one process** (one container) to keep the demo simple. They're separate classes behind interfaces, so the workers can move to their own deployment when load requires it (section 16).

---

## 4. Interfaces

### 4.1 Incoming event: `annuities.activated.v1`

Published by the activation system. Message key = `annuityId`, so all events for one annuity stay in order.

```json
{
  "eventId": "7c1e9a52-3b0f-4a7e-9d43-1f2b8c6d0e11",
  "eventType": "AnnuityActivated",
  "schemaVersion": 1,
  "occurredAt": "2026-11-30T08:00:00Z",
  "annuityId": "ANN-100245",
  "clientId": "C-78456",
  "paymentAmount": 18500.00,
  "paymentFrequency": "MONTHLY",
  "paymentDay": 25,
  "bankAccountId": "BA-4598"
}
```

**Validation rules (instruction creator):**
- `eventId` is a GUID; `schemaVersion` is `1`.
- All fields required. IDs match their formats (`ANN-`, `C-`, `BA-` followed by digits).
- `paymentAmount` greater than 0, at most 2 decimal places, at most a configured ceiling. Currency is ZAR.
- `paymentFrequency` is one of `MONTHLY`, `QUARTERLY`, `ANNUALLY`.
- `paymentDay` is 1 to 28, so the day exists in every month (assumption A4).

A message that isn't valid JSON at all is still saved in the inbox first, then rejected with reason `MalformedPayload` and moved to `RejectedInboxMessage`. That table is our dead-letter store (like TFG's dead-letter and unmatched payment tables): nothing is thrown away, everything is visible in one place, and the inbox stays lean. The rule for what leaves the inbox: a **rejection** is a verdict on the message itself (it will not change on a retry), so it moves out; a **failure** (the eligibility service was down too often) is about our circumstances, so the row stays in the inbox as `Failed` for a person to put back to `Received`. The inbox therefore has no rejection columns and only three states: Received, Processed, Failed. Its `EventId` and (topic, partition, offset) are unique too, so a redelivery of a rejected message is still recognised as a duplicate.

### 4.2 Outgoing events

| Topic | Key | When | Payload |
|---|---|---|---|
| `annuities.payment-instruction-status.v1` (compacted) | instruction id | Every status change | Section 9 |
| `annuities.payment-instruction-rejections.v1` | annuity id | An activation couldn't become an instruction (invalid, not eligible, already active, malformed) | `eventId`, `sourceEventId`, `annuityId`, `reasonCode`, `reason`, `occurredAt` |

### 4.3 Status API (through the gateway)

All endpoints are versioned under `/api/v1` and need a bearer token with scope `payment-instructions.read`. Errors use RFC 7807 `ProblemDetails`. Every endpoint can also return `401` (no or invalid token) and `403` (valid token, wrong scope).

| Method & path | Purpose | Responses |
|---|---|---|
| `GET /payment-instructions/{id}` | Latest status | `200`, `404` |
| `GET /payment-instructions?annuityId=` | Instructions for an annuity | `200` |
| `GET /payment-instructions/{id}/history` | Audit trail of status changes | `200`, `404` |
| `GET /health/live`, `GET /health/ready` | Liveness; readiness (database, Kafka). Anonymous, internal network only, not routed by the gateway. | `200` / `503` |

There's no `POST`: instructions are only created from activation events, so there is exactly one way in.

---

## 5. Data model (SQL Server)

```mermaid
erDiagram
    PaymentInstructionStatus ||--o{ PaymentInstruction : "StatusId"
    InboxMessageStatus ||--o{ InboxMessage : "StatusId"
    InboxMessage ||--o| RejectedInboxMessage : "moved here when rejected"
    PaymentInstruction ||--o{ PaymentInstructionAudit : "has history"

    InboxMessageStatus {
        tinyint Id PK "1 Received, 2 Processed, 4 Failed (3 retired)"
        varchar Name UK
    }
    PaymentInstructionStatus {
        tinyint Id PK "1 Pending ... 7 Cancelled"
        varchar Name UK
    }
    InboxMessage {
        bigint Id PK
        uniqueidentifier EventId UK "null only when the payload is malformed"
        varchar Topic
        int Partition
        bigint Offset "UX on Topic, Partition, Offset"
        nvarchar Payload "the full message, untouched"
        tinyint StatusId FK
        int ProcessingAttempts
        datetime2 NextAttemptAtUtc
        datetime2 ReceivedAtUtc
        datetime2 ProcessedAtUtc
    }
    RejectedInboxMessage {
        bigint Id PK "the id it had in the inbox"
        uniqueidentifier EventId UK
        bigint Offset "UX on Topic, Partition, Offset"
        nvarchar Payload "the full message, untouched"
        varchar AnnuityId
        varchar RejectionReasonCode
        nvarchar RejectionDetail
        datetime2 RejectedAtUtc
    }
    PaymentInstruction {
        uniqueidentifier Id PK
        varchar Reference UK "P-12345, sent as Idempotency-Key"
        uniqueidentifier SourceEventId UK "the activation event"
        varchar AnnuityId
        varchar ClientId
        decimal Amount "18,2"
        char Currency "ZAR"
        varchar Frequency
        tinyint PaymentDay
        varchar BankAccountId "a reference, never an account number"
        tinyint StatusId FK
        int StatusVersion "goes up with every change, sent on events"
        int SubmissionAttempts
        int ReconciliationAttempts
        datetime2 NextAttemptAtUtc
        datetime2 LeaseExpiresAtUtc
        varchar ExternalPaymentId
        varchar LastErrorCode
        datetime2 CreatedAtUtc
        datetime2 UpdatedAtUtc
        rowversion RowVersion
    }
    PaymentInstructionAudit {
        bigint Id PK
        uniqueidentifier PaymentInstructionId FK
        tinyint FromStatusId
        tinyint ToStatusId
        varchar Reason
        varchar Actor "a worker name or client_id"
        varchar TraceId
        datetime2 OccurredAtUtc
    }
    OutboxMessage {
        bigint Id PK "also the publish order"
        uniqueidentifier EventId UK
        varchar Topic
        varchar MessageKey
        varchar EventType
        nvarchar Payload
        datetime2 CreatedAtUtc
        datetime2 PublishedAtUtc "null until Kafka confirms"
        int PublishAttempts
        varchar LastError
    }
```

All times are `datetime2(7)` in UTC.

### 5.1 Status lookup tables

Every status is stored as a `TINYINT` with a foreign key to a small lookup table (`PaymentInstructionStatus`, `InboxMessageStatus`).
- **Smaller and faster:** 1 byte per row instead of 10–20, so indexes are smaller and more of them stay in memory.
- **Only valid values:** the foreign key refuses anything that isn't in the lookup table.
- **No join in the hot path:** the workers filter on the number (`WHERE StatusId = 1`). The join to the 7-row table only happens when a person reads the data.
- **The code and the database can't drift:** the C# enums have explicit values (`Pending = 1, Submitting = 2, Unknown = 3, Succeeded = 4, Failed = 5, ManualReview = 6, Cancelled = 7`). The migration seeds the same numbers, and a test fails if they ever differ.
- **Readable in SSMS:** the views `vw_PaymentInstruction`, `vw_InboxMessage` and `vw_RejectedInboxMessage` join the names in, so `SELECT … FROM vw_PaymentInstruction` shows `Unknown`, not `3`.

There's no separate status-history table: the audit table already records every change.

### 5.2 Constraints that stop duplicates in the database itself

| Constraint | What it prevents |
|---|---|
| `UX_InboxMessage_EventId` (filtered `WHERE EventId IS NOT NULL`) | The activation system publishing the same event twice creating two instructions |
| `UX_InboxMessage_Topic_Partition_Offset` | Kafka redelivering the same message (after a crash or rebalance) creating a second inbox row, even for a malformed message |
| `UX_PaymentInstruction_SourceEventId` | One inbox message creating two instructions, even if two creators race |
| `UX_PaymentInstruction_Reference` | Two instructions with the same reference |
| `UX_PaymentInstruction_ActivePerAnnuity ON (AnnuityId) WHERE StatusId NOT IN (5, 7)` (Failed, Cancelled) | Two active instructions for one annuity (the business rule) |
| `RowVersion` | Two workers overwriting each other's update (optimistic concurrency) |

### 5.3 Indexes for the workers (filtered, so they stay tiny)

| Index | Used by |
|---|---|
| `IX_InboxMessage_Due ON (NextAttemptAtUtc) WHERE StatusId = 1` | Instruction creator |
| `IX_PaymentInstruction_Due ON (StatusId, NextAttemptAtUtc) WHERE StatusId IN (1, 2, 3)` | Instruction submitter and reconciler workers |
| `IX_OutboxMessage_Unpublished ON (Id) WHERE PublishedAtUtc IS NULL` | Outbox publisher |

However large the tables grow, each worker searches only the rows that still need work.

**Schema changes** are EF Core migrations, applied by a one-off `db-migrate` container that uses a separate migration login. Raw SQL that EF can't express (the views, the archive procedures) goes inside the migrations.

---

## 6. State machine

```mermaid
stateDiagram-v2
    [*] --> Pending: created from a valid, eligible activation
    Pending --> Submitting: worker claims it (lease)
    Submitting --> Succeeded: Payment Service says succeeded
    Submitting --> Failed: business rejection (4xx, not retryable)
    Submitting --> Pending: not processed (503, 429, refused), attempts left, backoff
    Submitting --> Unknown: timeout, 500/502/504, outcome not known
    Submitting --> Unknown: lease expired (crash mid-call)
    Submitting --> ManualReview: transient error, attempts exhausted
    Unknown --> Succeeded: status query finds it succeeded
    Unknown --> Failed: status query finds it failed
    Unknown --> Pending: status query says "never received", safe to resend
    Unknown --> Unknown: status query itself fails, backoff
    Unknown --> ManualReview: reconciliation attempts exhausted
    ManualReview --> Pending: operator decides Resend (same reference)
    ManualReview --> Succeeded: operator decides MarkSucceeded (provider payment id)
    ManualReview --> Cancelled: operator decides Cancel
    Succeeded --> [*]
    Failed --> [*]
    Cancelled --> [*]
```

- **`Submitting` uses a lease** (`LeaseExpiresAtUtc`), renewed and saved just before each call so a slow batch can't let a later instruction's lease expire while it waits its turn. If the process crashes mid-call, the lease runs out and the instruction reconciler treats the row as `Unknown`. It never blindly resends it.
- **Every transition** writes an audit row and an outbox event in the same transaction as the status change, and increments `StatusVersion`.
- `Succeeded`, `Failed` and `Cancelled` are final. `ManualReview` waits for a person, who resolves it with `POST /api/v1/payment-instructions/{id}/review` (scope `payment-instructions.review`, held only by the `operations-console` client). The same client can cancel an instruction with `POST .../{id}/cancel` so it can be corrected: Pending and ManualReview at once, Succeeded through `CancelRequested`, where the reconciler gets the Payment Service to cancel it first.

The inbox has its own, smaller lifecycle: `Received` → `Processed` (instruction created) or `Failed` (eligibility couldn't be reached after the attempt limit; alert). A rejected message (invalid, not eligible, already active, malformed) has no inbox status: it moves to `RejectedInboxMessage` in the same save as its rejection event.

---

## 7. Integration pattern and how failures are handled

### 7.1 From activation event to instruction
```mermaid
sequenceDiagram
    autonumber
    participant A as Activation system
    participant K as Kafka
    participant C as Activation consumer
    participant D as SQL Server
    participant I as Instruction creator
    participant E as Eligibility (stub)
    A->>K: publish AnnuityActivated (eventId E1)
    K->>C: deliver message (partition 0, offset 42)
    C->>D: INSERT InboxMessage (E1, Received)
    alt E1 or offset 42 already saved
        D-->>C: unique index violation: duplicate, ignore it
    end
    C->>K: store offset 42 (only now)
    I->>D: read due Received rows (oldest first)
    I->>I: validate payload
    I->>E: is ANN-100245 eligible?
    E-->>I: yes
    I->>D: BEGIN TRAN: insert instruction (Pending, P-12345)<br/>+ audit + outbox event + inbox row Processed. COMMIT
```

If the creator crashes before `COMMIT`, nothing was written, and the inbox row is still `Received`, so it's picked up again. If two creators race for the same row, `UX_PaymentInstruction_SourceEventId` lets only one win.

### 7.2 Submitting it, including the P-12345 timeout
```mermaid
sequenceDiagram
    autonumber
    participant W as Instruction submitter
    participant D as SQL Server
    participant P as Payment Service
    participant R as Instruction reconciler
    participant O as Outbox publisher
    participant K as Kafka status topic
    W->>D: claim due Pending rows (UPDLOCK, READPAST)<br/>set Submitting + lease, attempts + 1
    W->>P: POST /payments (Idempotency-Key: P-12345, R18,500)
    P->>P: processes the payment
    P--xW: response lost (timeout)
    W->>D: status = Unknown, NextAttemptAtUtc = now + backoff<br/>+ audit + outbox event (one transaction)
    Note over W,D: Nothing is resent here.<br/>"Unknown" is not "Failed".
    R->>D: claim due Unknown rows
    R->>P: GET /payments/P-12345
    P-->>R: 200 Succeeded (ext id PAY-889)
    R->>D: status = Succeeded + audit + outbox event (one transaction)
    O->>D: read unpublished rows (oldest first)
    O->>K: publish P-12345 Unknown, then P-12345 Succeeded (key = instruction id)
    O->>D: mark rows published
```

### 7.3 Resilience settings (`Microsoft.Extensions.Http.Resilience`, Polly)
| Policy | Setting | Why |
|---|---|---|
| Attempt timeout | 5 s per call | Don't hold a worker on a hung connection |
| In-process retry | **None on `POST`** | A retried POST hides an unknown outcome. Retries happen at the workflow level, where the state is recorded first |
| Retry on `GET` status | 2 retries, exponential backoff with jitter | Reads are safe to repeat |
| Circuit breaker | Opens at a 50% failure rate over 30 s (minimum 10 calls), stays open 30 s | Stop hammering a service that's down |
| Workflow backoff | `min(2^attempt × 10 s, 15 min)` + jitter | Spreads retries; avoids a thundering herd when the service recovers |
| Limits | 5 submission attempts, 10 reconciliation attempts, 5 eligibility attempts (configurable) | **No endless retries**: after the limit, `ManualReview` (or inbox `Failed`) + alert |

**What each Payment Service response means:**
| Response | Our action |
|---|---|
| `2xx` succeeded | `Succeeded`, store the external payment id |
| `2xx` failed / `4xx` business rejection | `Failed` (final), store the reason code |
| `409` "already processed with this key" | Treat as the original result (query it) |
| `503`, 429, connection refused, circuit open | `Pending` again with backoff (not processed) |
| `500`, `502`, `504` (any 5xx but 503) | `Unknown`: the payment may have gone through (a proxy timed out, or the service failed after committing), so check before resending |
| **Timeout / connection dropped after sending** | **`Unknown`**: reconcile, never assume |

### 7.4 The consumer's own failure handling
- **Offsets:** `EnableAutoOffsetStore = false`. The offset is stored only after the inbox insert commits (or is refused as a duplicate). A crash in between means redelivery, which the unique indexes absorb.
- **Database down:** the consumer doesn't store the offset, waits with backoff and retries the same message. It never skips ahead. The lag metric and alert show the backlog.
- **Start position:** a new consumer group starts at the earliest message (a missed activation is a missed payment); an existing group resumes from its committed offset.

---

## 8. The P-12345 problem: how each risk is prevented

| Risk | How it's prevented | Where it's demonstrated |
|---|---|---|
| **Duplicate payment** | (1) The same reference `P-12345` is the idempotency key on every call, so the Payment Service returns the original result instead of paying twice. (2) After a timeout we **query before resending**. (3) Unique indexes stop one activation becoming two instructions, and stop two active instructions for one annuity. (4) Row locking (`UPDLOCK, READPAST`) and row versions stop two workers sending the same instruction. | Integration test: mock processes and then times out; assert exactly **one** payment at the mock and the instruction ends `Succeeded`. Test: the same activation event consumed twice creates one instruction. |
| **Lost payment** | The message is in the inbox before the offset is stored; the instruction is committed before any external call; a crash mid-call leaves an expired lease that reconciliation picks up; status events go through the outbox. | Test: a lease expires mid-submission; reconciliation resolves the instruction. |
| **Inconsistent state** | One state machine in the domain; invalid transitions throw. Status, audit and outbox event are written in one transaction. Optimistic concurrency on `RowVersion`. | Unit tests on every transition; concurrency test with two workers. |
| **Endless retries** | Attempt counters on the row, capped backoff, circuit breaker, then `ManualReview` + alert + metric. | Test: mock always returns `503`; assert `ManualReview` after 5 attempts and no further calls. |

**The assumption this depends on (A1):** the Payment Service honours an idempotency key and supports a status lookup by our reference. If a real provider doesn't, the fallback is reconciliation against its settlement report before any resend, with `Unknown` instructions held for a person to decide (section 16).

---

## 9. The outbox, and making the latest status available (requirement 7)

### 9.1 The problem it solves
Every status change has to do two things: **save** the new status in the database, and **tell** other systems through Kafka. Done separately, a crash in between leaves them disagreeing:
- saved but not published → the database says `Succeeded`, finance never hears about it;
- published but not saved → finance thinks it's paid, the database still says `Pending`.

### 9.2 The solution
Don't publish directly. Write a row into the `OutboxMessage` table **in the same transaction** as the status change, so both are saved or neither is. A separate background job, the **outbox publisher**, reads unsent rows and publishes them.

Only one replica publishes at a time. Each run opens a transaction and takes the SQL Server application lock `PaymentInstructions.OutboxPublisher` (`sp_getapplock`, owned by the transaction, timeout 0); a replica that can't get it skips the run. Row-level claims with `READPAST`, as the other workers use, would let a second replica skip a locked event and publish the next event for the same instruction first. Each outbox row also stores the W3C `traceparent` of the change, and the publisher sends it as a Kafka header.

### 9.3 When an outbox row is saved: on every status change, and at no other time
| When | Status change saved | Outbox row saved in the same transaction |
|---|---|---|
| Instruction creator makes the instruction | → `Pending` | "P-12345 is Pending" |
| Instruction submitter claims it | `Pending` → `Submitting` | "P-12345 is Submitting" |
| The call times out | `Submitting` → `Unknown` | "P-12345 is Unknown" |
| Reconciliation finds it was paid | `Unknown` → `Succeeded` | "P-12345 is Succeeded" |
| (Instead of an instruction) the activation is invalid | inbox → `RejectedInboxMessage` | "ANN-100245 rejected: reason" (rejections topic) |

### 9.4 What a row holds
The columns are in section 5. The payload is **only the status message**, not the annuity request (that stays in the inbox):
```json
{
  "eventId": "b4f0…",
  "eventType": "PaymentInstructionStatusChanged",
  "schemaVersion": 1,
  "occurredAt": "2026-11-30T08:00:05Z",
  "instructionId": "9d2c…",
  "reference": "P-12345",
  "annuityId": "ANN-100245",
  "status": "Succeeded",
  "previousStatus": "Unknown",
  "statusVersion": 4
}
```
No bank details, amounts or client personal data. Consumers that need more call the API with the right permissions.

### 9.5 The publisher
```mermaid
flowchart LR
    subgraph svc["Payment Instruction Service"]
        change["Any status change<br/>(creator, submission or instruction reconciler)"]
        tx[("ONE SQL transaction:<br/>1. update PaymentInstruction.StatusId<br/>2. insert audit row<br/>3. insert OutboxMessage")]
        pub["Outbox publisher<br/>(every second, oldest first)"]
    end
    topic[["annuities.payment-instruction-status.v1<br/>key = instruction id<br/>compacted: keeps the latest per instruction"]]
    c1["Client communications"]
    c2["Finance / general ledger"]
    c3["Operations dashboard"]
    api["GET /api/v1/payment-instructions/{id}<br/>via gateway, read scope"]

    change --> tx
    tx --> pub
    pub -->|"publish, then set PublishedAtUtc"| topic
    topic -->|"own consumer group"| c1
    topic -->|"own consumer group"| c2
    topic -->|"own consumer group"| c3
    c1 -.->|"need more detail"| api
```
Every second it reads rows with `PublishedAtUtc IS NULL`, oldest first; publishes each one (`Acks = All`, idempotent producer); and sets `PublishedAtUtc` once Kafka confirms. If Kafka is down, rows wait and go once it's back; the `outbox_oldest_unpublished_age_seconds` metric and alert show the backlog. A failed publish increments `PublishAttempts` and records `LastError`; a row is retried in order, never skipped.

### 9.6 How consumers always end up with the latest status
- **Ordering:** the key is the instruction id, so one instruction's events stay in order on one partition. The publisher sends oldest first.
- **`statusVersion`:** goes up by one with each change. A consumer ignores an event with a lower number than it already has, so a duplicate or late event can't overwrite a newer status.
- **At least once:** if the publisher crashes after sending but before setting `PublishedAtUtc`, the event is sent again. Consumers de-duplicate on `eventId` or `statusVersion`.
- **Log compaction:** Kafka keeps at least the latest event per instruction, so a new consumer can read from the start and build every instruction's current status.
- **Own consumer group per consuming system**, so each receives every event independently.

### 9.7 Inbox and outbox together
| | Inbox | Outbox |
|---|---|---|
| Direction | Messages **coming in** ("annuity activated") | Messages **going out** ("status changed") |
| Saved when | We consume a message from Kafka | Any status change, in the same transaction |
| Holds | The **full original payload** | Only the **status event** |
| Protects against | Losing or double-processing an activation | The database and Kafka disagreeing |

---

## 10. Archiving: keeping the working tables lean

The inbox and outbox get a new row for every activation and every status change, so they grow without end unless something cleans them up.

### 10.1 Two layers
1. **Workers only read unfinished rows** through filtered indexes (section 5.3). Processing stays fast however big the tables get.
2. **A nightly archive job** moves finished rows out, so the storage stays small too.

### 10.2 How the archive job works
- Runs off-peak (02:00 by default; configurable).
- **Only finished rows move:** outbox rows with `PublishedAtUtc` set; `Processed` inbox rows; rejected messages from `RejectedInboxMessage` (inbox retention, so a redelivery is still recognised for longer than Kafka keeps the message). **Unfinished rows (`Received`, `Failed`, unpublished) are never touched**, so nothing that still needs work can be archived by mistake.
- **Moved, not deleted:** rows go to `archive.InboxMessage`, `archive.RejectedInboxMessage` and `archive.OutboxMessage` (same columns, no foreign keys), kept for audit and investigation.
- **Small batches:** each batch is a single statement, `DELETE TOP (4000) … OUTPUT DELETED.* INTO archive.OutboxMessage`. A row can't end up in both tables or in neither, and batches below 5,000 rows avoid SQL Server escalating to a table lock, so the workers keep running.
- Retention periods and batch size come from configuration.

### 10.3 Retention
| Table | Stays hot for | Why |
|---|---|---|
| `OutboxMessage` (published) | 7 days | Long enough to answer "was this event sent?" |
| `InboxMessage` (processed / rejected) | 30 days, and **always longer than the Kafka topic's retention (7 days)** | The inbox's unique `EventId` and offset are what catch a redelivered message. Archiving a row while Kafka could still redeliver it would let a duplicate through. The job refuses to start if configured otherwise. |
| `PaymentInstruction` | Not archived | The business record. The filtered indexes keep the workers fast. |
| `PaymentInstructionAudit` | Per the records-retention policy (assumption A9) | Regulated financial records. Moved to the archive yearly, never deleted. Not built in the prototype. |

Second safety net: even if a duplicate activation got past the inbox, `UX_PaymentInstruction_ActivePerAnnuity` refuses a second active instruction for the same annuity.

### 10.4 Watching it
- Metrics: `archive_rows_moved_total{table}`, `archive_last_success_timestamp_seconds`, rows per working table.
- Alerts: the archive job hasn't succeeded in 26 hours; the oldest unpublished outbox row is older than 5 minutes.

### 10.5 At production volume
Partition the inbox and outbox by month. A whole month moves to the archive in one metadata-only `SWITCH` instead of row by row. Too much for the prototype; it's the next step (section 16).

---

## 11. Security: authentication and service-to-service trust

Being on the same network proves nothing. Each application has its **own identity** and is only allowed to do what it needs. Secrets live in Vault, at known paths, and nowhere else.

### 11.1 Kafka: who can read and write each topic
| Kafka user (SASL) | Password in Vault at | Allowed |
|---|---|---|
| `annuity-activation` | `secret/annuity-activation` | **Write** `annuities.activated.v1`; read `annuities.payment-instruction-rejections.v1` |
| `payment-instruction-service` | `secret/payment-instruction-service` | **Read** `annuities.activated.v1` (its own group); **write** the status and rejections topics |
| `payment-status-reader` (a consumer) | `secret/payment-status-reader` | **Read** the status topic (its own group) |

The broker uses SASL authentication with ACLs, so a client can't publish fake activations or read topics it has no business with.

### 11.2 HTTP: how a call is allowed through
```mermaid
sequenceDiagram
    autonumber
    participant U as Consuming app (status reader)
    participant V as Vault
    participant K as Keycloak
    participant G as API Gateway
    participant S as Payment Instruction Service
    U->>V: at startup: read secret/payment-status-reader
    U->>K: POST /token grant_type=client_credentials
    K-->>U: JWT (aud=payment-instruction-api, scope=payment-instructions.read, 5 min)
    Note over U: token cached, refreshed 30 s before expiry
    U->>G: GET /api/v1/payment-instructions/{id} + Bearer JWT
    G->>G: verify signature (Keycloak JWKS), issuer, audience, expiry, scope, rate limit
    alt token invalid or scope missing
        G-->>U: 401 / 403 (request never reaches the service)
    else valid
        G->>S: forward request + original Bearer JWT
        S->>S: validate the token again + authorisation policy
        S-->>G: 200 status
        G-->>U: 200 status
    end
```
The same pattern applies outbound: the Payment Instruction Service reads its client secret from Vault, gets a token with scope `payments.submit payments.read`, caches it, and sends it to the Payment Service, which rejects any call without it.

### 11.3 Who can do what over HTTP
| Application (OAuth2 client) | Secret in Vault at | Scopes | Used for |
|---|---|---|---|
| `payment-status-reader` | `secret/payment-status-reader` | `payment-instructions.read` | Reading status and history |
| `payment-instruction-service` | `secret/payment-instruction-service` | `payments.submit`, `payments.read` | Calling the Payment Service |
| `payment-operations` (support staff, later) | n/a (user login) | `payment-instructions.read`, `payment-instructions.resolve` | Resolving `ManualReview` |

- Tokens are **audience-bound**: a token issued for the Payment Service is rejected by the status API and the other way round.
- **Why check the token twice:** the gateway stops bad traffic early and centrally; the service checks again because the gateway could be misconfigured or bypassed from inside the network (defence in depth).

### 11.4 Secrets and credentials
| Secret | Where it lives | Who reads it |
|---|---|---|
| Client ID and secret per application | Vault `secret/<application>` | That application only |
| SQL Server application login (read/write data, no schema changes) | Vault `secret/payment-instruction-service` | The service |
| SQL Server migration login (schema changes) | Vault `secret/db-migrations` | The migration job only |
| Kafka SASL username and password | Vault `secret/<application>` | That application |

At startup the service resolves configuration values of the form `VAULT:<path>:<key>` (set as environment variables in Compose), so configuration holds **where** a secret is, never the secret itself. If Vault can't be reached, startup fails with a message naming the key.

**Each application gets its own Vault token** with a policy that can read only its own path (`secret/data/payment-instruction-service`, `secret/data/db-migrations`). No application uses the root token.

### 11.5 What the prototype simplifies
| In the prototype | In production |
|---|---|
| Vault in **dev mode**, seeded by a script, token from an environment variable | Vault in HA mode, Kubernetes auth (the pod's service account), secrets rotated |
| HTTP and SASL/PLAIN inside the Docker network | TLS everywhere: SASL_SSL for Kafka, **mTLS** between services |
| Keycloak realm imported from a file | The organisation's identity provider (e.g. Entra ID); certificates or workload identity instead of client secrets |
| The mock Payment Service trusts our Keycloak | A real provider usually needs mTLS plus its own credentials and request signing |

---

## 12. Production readiness

| Concern | What's in the build |
|---|---|
| **Logging** | Serilog, structured JSON to stdout. Every line carries `TraceId`, `EventId` or `InstructionReference`, `Status`, `Attempt`. Never names, bank details or amounts with client IDs. |
| **Metrics** | prometheus-net, `/metrics`. `inbox_messages_received_total{outcome}` (saved, duplicate), `inbox_messages_processed_total{outcome}` (created, rejected, failed), `instructions_by_status` (gauge), `submissions_total{outcome}`, `oldest_unknown_age_seconds`, `manual_review_total`, `payment_service_request_duration_seconds`, `circuit_breaker_open`, `outbox_oldest_unpublished_age_seconds`, `outbox_publish_failures_total`, `archive_rows_moved_total{table}`, `archive_last_success_timestamp_seconds`, `worker_failures_total{worker}`. Consumer lag is visible in Kafka UI; in production it comes from a Kafka exporter. |
| **Tracing** | OpenTelemetry for ASP.NET Core, HttpClient and SqlClient; a span per worker iteration and one per instruction step. The activation's `traceparent` header is kept on the inbox row and the instruction, and creation, submission and reconciliation run under it, so an instruction has one trace id from activation to final status. That id is saved on every audit and status-check row; status events carry `traceparent` on. Exported to Jaeger (optional Compose profile). |
| **Alerting** (Prometheus rules in `monitoring/`, with `promtool` tests) | Any instruction in `ManualReview` · oldest `Unknown` older than 15 min · submission failure rate over 20% for 10 min · circuit open more than 5 min · oldest unpublished outbox row older than 5 min · any activation rejected (moved to `RejectedInboxMessage`) or inbox row `Failed` · archive job not successful in 26 h · worker iterations failing repeatedly. In production also: consumer lag growing, readiness failing, a spike in `401`/`403` at the gateway. |
| **Health** | `/health/live` (process up) and `/health/ready` (SQL Server and Kafka reachable), used by Compose health checks and, in production, Kubernetes probes. |
| **Sensitive data** | Tokens and SASL logins everywhere (section 11); secrets in Vault; least-privilege database and Kafka users; `BankAccountId` is a reference, never an account number; tokens never logged. |

### What I need at 02:00 (without client data)
1. **Which instructions are affected:** references and statuses (`instructions_by_status`, the `ManualReview` list, rejected inbox rows).
2. **Since when:** the audit history with timestamps.
3. **What the Payment Service did:** HTTP status, latency, error codes, circuit-breaker state.
4. **What our service did:** attempt counts, next attempt time, last error code, the trace for that run.
5. **What came in:** the original activation message, untouched, in the inbox (or its archive).
6. **What changed:** deploy version (on every log line), configuration.

---

## 13. Technology choices

| Need | Choice | Why | Spring Boot equivalent |
|---|---|---|---|
| Language / framework | **.NET 10, ASP.NET Core** | The stack I build and support in production, so I can defend every line | Java 21, Spring Boot 3 |
| Architecture | Clean Architecture in the TFG project layout: Domain.* , Application.*, Infrastructure.*, Presentation.Api, one job per project | Business rules testable without infrastructure; each thing is easy to find | Hexagonal / ports and adapters |
| Database | **SQL Server 2022** (container) | ACID, filtered indexes, `UPDLOCK/READPAST` work queues, `OUTPUT INTO` archiving; I can inspect the data in SSMS | Same, or PostgreSQL |
| Data access | EF Core 10 | Mapped entities, row-version concurrency | Spring Data JPA |
| Migrations | EF Core migrations, run by a one-off container | Versioned with the code, reversible | Flyway / Liquibase |
| Messaging | **Kafka** (KRaft) + Kafka UI, Confluent.Kafka client | Event in, status fan-out out, replayable | Spring Kafka |
| HTTP resilience | `Microsoft.Extensions.Http.Resilience` (Polly) | Timeout, retry, circuit breaker in one pipeline | Resilience4j |
| Background work | `BackgroundService` workers | No extra scheduler to run or explain | `@Scheduled` / Spring Batch |
| Validation | FluentValidation | Rules in one place, easy to test | Bean Validation |
| Use cases | Plain handlers injected directly (no MediatR) | A few use cases; no library needed | Spring `@Service` |
| API gateway | **YARP** | Token validation, scope checks, rate limiting, in code I can explain | Spring Cloud Gateway |
| Identity provider | **Keycloak** (OAuth2 client credentials) | Real tokens, scopes and audiences locally | Same, with Spring Security OAuth2 |
| Secrets | **HashiCorp Vault** (dev mode) + VaultSharp | Secrets at known paths, read at startup, as I used in production | Spring Cloud Vault |
| Observability | Serilog, prometheus-net, OpenTelemetry tracing (+ Prometheus and Jaeger in a Compose profile) | Standard, vendor-neutral | Micrometer + OpenTelemetry |
| Tests | xUnit with plain `Assert`, Moq, `FakeTimeProvider`, Testcontainers (SQL Server), `WebApplicationFactory` | Real database where behaviour matters; no commercial-licence libraries | JUnit 5, Testcontainers, `@SpringBootTest` |
| Run everything | **Docker Compose** | One command starts the whole solution | Same |

---

## 14. Running it (Docker Compose)

```mermaid
flowchart TB
    subgraph compose["docker compose up"]
        mssql[("mssql<br/>SQL Server 2022<br/>host port 14333")]
        migrate["db-migrate<br/>EF Core migrations (runs once)"]
        kafka[["kafka<br/>KRaft, SASL + ACLs"]]
        kinit["kafka-init<br/>topics + ACLs (runs once)"]
        kui["kafka-ui<br/>localhost:8085"]
        svc["payment-instructions<br/>consumer + workers + status API<br/>(internal only)"]
        mock["mock-payment-service<br/>(internal only, admin on 8090)"]
        gw["gateway (YARP)<br/>localhost:8080"]
        kc["keycloak<br/>localhost:8180"]
        vault["vault (dev mode)<br/>localhost:8200"]
        seed["vault-seed<br/>writes secrets (runs once)"]
        subgraph obs["profile: observability (optional)"]
            prom["prometheus"]
            jaeger["jaeger"]
        end
    end
    migrate --> mssql
    kinit --> kafka
    svc --> mssql
    svc --> kafka
    svc --> mock
    kui --> kafka
    gw --> svc
    gw --> kc
    svc --> kc
    mock --> kc
    svc --> vault
    migrate --> vault
    seed --> vault
    prom --> svc
    svc --> jaeger
```

- Images come from MCR, Quay (Keycloak, Strimzi Kafka, Prometheus, Jaeger), GHCR (Kafka UI) and AWS ECR Public (Vault), so no Docker Hub login is needed.
- `docker compose up` starts the core: SQL Server, the migration, Kafka (with topics and ACLs), Kafka UI, Vault (seeded), Keycloak, the gateway, the service and the mock.
- **Demo:** `scripts/publish-activation.sh` publishes an `AnnuityActivated` message as the activation system's Kafka user; `scripts/show-data.sh` shows the rows; `scripts/watch-status-topic.sh` reads the status events as a consuming system; `scripts/mock-behaviour.sh` drives the fault modes. The README has the full demo.
- **Only the gateway is published for API calls.** The service sits on the internal network. `scripts/get-token.sh` fetches a read token; `scripts/status.sh` calls the API through the gateway.
- The mock's admin endpoint `POST /admin/behaviour` sets the next responses (`success`, `fail`, `unavailable`, `slow`, `process-then-timeout`), which drives the live demo.
- `docker compose --profile observability up` adds Prometheus (with the alert rules) and Jaeger.
- **Seeing the data in SSMS:** connect to `localhost,14333` with the login in `.env`. Port 14333 avoids clashing with a locally installed SQL Server on 1433. Use the views `vw_PaymentInstruction`, `vw_InboxMessage` and `vw_RejectedInboxMessage` to see status names and rejections.
- Memory: SQL Server (~2 GB), Kafka (~1 GB) and Keycloak (~0.7 GB) are the heavy parts; the observability profile is optional for that reason.

---

## 15. Assumptions

| # | Assumption |
|---|---|
| A1 | The Payment Service accepts an idempotency key and offers a status lookup by our reference. (Common in payment APIs; the mock implements both.) |
| A2 | One instruction is a **standing instruction** for an annuity (monthly, etc.). Executing each month's payment is the Payment Service's job. |
| A3 | At most one active instruction per annuity. Values can't be amended: a correction is `POST /api/v1/payment-instructions/{id}/cancel`, then the corrected activation creates a new instruction with a new reference. A Succeeded instruction is cancelled at the Payment Service first (`POST /payments/{reference}/cancel`, assumed idempotent; the mock implements it), and the annuity stays held until it confirms. |
| A4 | `paymentDay` is limited to 1–28 so it exists in every month. A real rule might use the last business day instead. |
| A5 | Eligibility comes from the annuity domain; it's stubbed with a few fixed annuities (active, suspended, unknown). |
| A6 | `bankAccountId` is a reference to bank details held elsewhere; we never see account numbers. |
| A7 | Currency is always ZAR. |
| A8 | The activation system publishes an `AnnuityActivated` event with a unique `eventId` (the brief says "receives a request similar to"; an event fits "once an annuity has been activated"). |
| A9 | Audit records follow the organisation's records-retention policy; the prototype keeps them all. |
| A10 | Consuming systems and the Payment Service are registered OAuth2 clients; in reality the Payment Service would more likely require mTLS and its own credentials (section 11.5). |

---

## 16. Engineering judgement

**Deliberately simplified**
- Consumer, workers and API in one process.
- Eligibility stubbed; the mock keeps payments in memory.
- Vault in dev mode; plain HTTP and SASL/PLAIN inside the Docker network (section 11.5).
- Polling workers instead of a webhook from the Payment Service.
- One Kafka broker, no schema registry.

**Before production**
- Vault HA with Kubernetes auth and rotation; TLS/mTLS everywhere; the organisation's identity provider.
- Real eligibility integration, with a contract test against the annuity team's API.
- An operator endpoint/UI for `ManualReview` and inbox `Failed` rows (retry or close, with a reason, audited).
- Daily reconciliation against the Payment Service's settlement report, as a second safety net.
- Schema registry (Avro/JSON Schema) for the events.
- Monthly partitioning of the inbox and outbox (section 10.5); yearly audit archiving.
- Load and chaos testing.

**If usage grew tenfold, in order**
1. Run the workers as their own deployment and scale them out (the row locking already allows several workers).
2. More partitions on `annuities.activated.v1` and more consumer instances.
3. Partition the inbox and outbox; read replica for the status API.
4. Use Payment Service callbacks (webhooks) instead of polling, if offered.

---

## 17. Relation to my production experience

I've built this pattern in production: a .NET service that consumes payment events from Kafka, **stores each one in an inbox table before processing**, then creates an order and a payment in two downstream APIs with progress flags, Polly resilience and a dead-letter table. Reviewing it afterwards, I found the exact risk this case study describes: a crash after the downstream API succeeds but before the flag is saved could create a duplicate. This design closes that gap: the reference is the idempotency key from the first attempt, a timeout leads to a status check rather than a resend, and every status change and its event are saved in one transaction.

The security model is the one I worked with too: each application's client ID and secret held in Vault, a client-credentials token from the identity provider, cached and refreshed shortly before it expires, and the gateway letting the call through only with a valid token.
