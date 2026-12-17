# Annuity Payment Instruction Service

> **Confidential:** built for one selection process (Sanlam, Senior Software Engineer case study). Keep this repository private; don't publish or reuse it outside that process.

A resilient payment-instruction service for Life Annuities. When an annuity is activated, the service receives an `AnnuityActivated` event from Kafka, validates it, checks eligibility, creates a payment instruction and submits it to an unreliable external Payment Service. It never pays twice, never loses a payment and never retries forever. Every status change is published for other systems.

**The core rule:** a timeout is not a failure. It means *unknown*, and the service asks the Payment Service what happened before doing anything else.

- **Answers to the brief, section by section: [docs/case-study-response.md](docs/case-study-response.md)**
- Plain-language guide: [docs/how-it-works.html](docs/how-it-works.html)
- Design: [docs/architecture.md](docs/architecture.md) (rendered: [docs/architecture.html](docs/architecture.html)). Start with "the whole flow in plain language".
- Assumptions: [docs/architecture.md § 15](docs/architecture.md#15-assumptions)
- How AI was used: [AI-USAGE.md](AI-USAGE.md)

## Run it

**You need:** Docker Desktop with about 6 GB of memory for containers, and a bash shell (Git Bash on Windows) for the demo scripts. The .NET 10 SDK is only needed to run the tests.

```bash
cp .env.example .env                 # local development secrets; seeds Vault, Keycloak, SQL Server, Kafka
docker compose up --build -d         # first build takes a few minutes
docker compose ps                    # wait until payment-instructions is "healthy"
```

Every image comes from MCR, Quay, GHCR or AWS ECR Public, so no Docker Hub login is needed.

| What | Where |
|---|---|
| Status API, through the gateway (token required) | http://localhost:8080/api/v1/payment-instructions |
| Kafka UI (topics, messages, consumer groups) | http://localhost:8085 |
| SQL Server (SSMS: `localhost,14333`, login `sa`, password from `.env`) | `localhost,14333` |
| Keycloak (admin / password from `.env`) | http://localhost:8180 |
| Vault (token from `.env`) | http://localhost:8200 |
| Mock Payment Service admin (fault injection) | http://localhost:8090/admin/payments |
| Prometheus and Jaeger (`docker compose --profile observability up -d`) | http://localhost:9090, http://localhost:16686 |

The service itself is not published to the host. HTTP goes through the gateway, and work arrives through Kafka.

In SSMS, use the views `vw_PaymentInstruction`, `vw_PaymentInstructionAudit`, `vw_PaymentInstructionStatusCheck`, `vw_InboxMessage` and `vw_RejectedInboxMessage`. They show status names instead of numbers. A rejected activation leaves the inbox straight away and is kept, with its payload and reason, in `RejectedInboxMessage`.

## Debugging in Visual Studio

Step-by-step, one Kafka UI message per scenario: [docs/manual-test-scenarios.md](docs/manual-test-scenarios.md). Or run a scenario script, e.g. `scripts/scenarios/b-response-lost-p12345.sh`: it sets the mock, publishes the message and prints which `Debug: <job> only` profile to run next (all 13 are listed in that document).


Run the infrastructure in Docker and the service in Visual Studio, so you can step through it from the Kafka message to the payment.

1. `docker compose up -d`, then `docker compose stop payment-instructions`. Otherwise the container and Visual Studio share the Kafka partitions and both pick up work. To call your Visual Studio session through the gateway as well: `docker compose -f docker-compose.yml -f docker-compose.debug.yml up -d --no-deps gateway`.
2. Start `PaymentInstructions.Presentation.Api` with the launch profile **Debug against docker compose**. It reaches SQL Server on `localhost,14333`, Kafka on `localhost:29092`, Keycloak on `8180`, Vault on `8200` and the mock on `8090`. Secrets still come from Vault, through keys whose connection strings point at `localhost`.
3. `scripts/publish-activation.sh ANN-123456` and follow it through the code (the order it runs in):

| Step | Where to put the breakpoint |
|---|---|
| 1. Kafka message arrives, saved to the inbox, then the offset is stored | `Infrastructure.Kafka/Consumers/ActivationConsumerWorker.SaveToInboxThenStoreOffsetAsync` → `Application.Handlers/Kafka/Consumers/AnnuityActivatedHandler.SaveToInboxAsync` |
| 2. Validate, check eligibility, create the instruction (P-xxxxx) | `Application.Service/Handlers/CreateInstructionFromInboxHandler.ValidateAndCreateInstructionAsync` |
| 3. Audit row and outbox event written in the same save | `Infrastructure.Persistence/Context/PaymentInstructionsDbContext.SaveChangesAsync` |
| 4. Claim and send to the Payment Service | `Application.Service/Handlers/SubmitDueInstructionsHandler.SendToPaymentServiceAsync` → `Application.Thirdparty.PaymentApi/Clients/PaymentClient` |
| 5. After a timeout: check the status | `Application.Service/Handlers/ReconcileInstructionsHandler.CheckStatusWithPaymentServiceAsync` (set `scripts/mock-behaviour.sh process-then-timeout` first) |
| 6. Status event published to Kafka | `Application.Service/Handlers/PublishOutboxHandler.PublishUnsentEventsAsync` |

The workers that call steps 2 and 4–6 on a timer are in `Application.BackgroundJobs`. To step through **one job at a time** without the others interleaving, pick a `Debug: <job> only` profile (activation consumer, instruction creator, instruction submitter, instruction reconciler, outbox publisher). Each sets `Workers__Only__0` to that job's name; leave `Workers:Only` empty (the default) to run them all. An unknown name stops the service at startup. Rows wait in the database between jobs, so you can run the creator, then switch profile and run the submitter on the same instruction. Keep the compose `payment-instructions` container stopped, or it will take the rows first. The status API is on http://localhost:5080 (it needs a token: `scripts/get-token.sh`). `PaymentInstructions.Migrator` has the same profile, which applies the EF migrations; the database already exists once compose has run, so you only need it to step through the migrations. Afterwards, `docker compose start payment-instructions`.

## Demo (about 10 minutes)

Every script is in `scripts/`. `scripts/show-data.sh` prints what SSMS would show: instructions, audit trail, inbox and outbox. `scripts/reset-data.sh` empties the database (working and archive tables, references back to P-12345) and the mock's payments, so a scenario can start from nothing; add `-y` to skip the question.

**1. The normal flow.**
```bash
scripts/publish-activation.sh ANN-100245          # the request from the brief
scripts/show-data.sh                              # P-12345: Pending → Submitting → Succeeded
scripts/watch-status-topic.sh                     # the status events another system receives (push)
scripts/status.sh ANN-100245                      # the same, pulled through the gateway with a token
```

**2. The case-study problem (P-12345 is processed, but the response is lost).**
```bash
scripts/mock-behaviour.sh process-then-timeout    # the mock pays, then answers too late
scripts/publish-activation.sh ANN-100246
scripts/show-data.sh                              # Unknown (TIMEOUT), then about 10 s later Succeeded (instruction-reconciler)
scripts/mock-behaviour.sh payments                # requestsReceived 1, executions 1: paid exactly once
```

**3. Timed out and never received.** The status check finds nothing, so the instruction is resent with the same reference.
```bash
scripts/mock-behaviour.sh slow
scripts/publish-activation.sh ANN-100247
scripts/show-data.sh                              # Unknown → Pending → Submitting → Succeeded, attempts 2
```

**4. Duplicates and bad input never become payments.**
```bash
scripts/publish-activation.sh ANN-100248 1200 11111111-1111-1111-1111-111111111111
scripts/publish-activation.sh ANN-100248 1200 11111111-1111-1111-1111-111111111111   # same eventId: ignored
scripts/publish-raw.sh '{not json'                                                   # kept in RejectedInboxMessage: MalformedPayload
scripts/publish-activation.sh ANN-200001                                             # suspended: RejectedInboxMessage, NotEligible
```

**5. Endless retries are impossible.**
```bash
scripts/mock-behaviour.sh unavailable 10
scripts/publish-activation.sh ANN-100249          # 5 attempts with growing waits (10 s, 20 s, 40 s...), then ManualReview
```
The automated test `PaymentServiceAlwaysUnavailable_StopsAtTheLimitInManualReview` shows the same thing in under a second.

Then a person resolves it, through the state machine and audited (only the `operations-console` client has the `payment-instructions.review` scope):
```bash
scripts/mock-behaviour.sh clear
scripts/review.sh P-12346 Resend "Provider was down all morning; confirmed nothing was received"   # back to Pending, sent again with the same key
# or: scripts/review.sh P-12346 MarkSucceeded "On the provider's settlement report" PAY-889
# or: scripts/review.sh P-12346 Cancel "Annuity closed; claims team to handle"
# To correct an instruction (amounts can't be amended): cancel it, then publish the corrected activation.
# Pending: cancelled at once (200). Succeeded: 202 CancelRequested, then cancelled at the Payment Service.
# scripts/cancel.sh P-12346 "Amount corrected by the annuity team"
```
If Keycloak was already running before this client was added, recreate it once so the realm is re-imported: `docker compose up -d --force-recreate keycloak`.

**6. Security.**
```bash
scripts/status.sh ANN-100245 --no-token           # 401 at the gateway
scripts/get-token.sh                              # client-credentials token from Keycloak (paste into jwt.io)
```
Kafka users have ACLs. For example, the activation system can't read the status topic. Vault gives each application its own token, and each token can read only that application's path.

## Tests

```bash
dotnet test PaymentInstructions.slnx
```

| Project | Tests | What it covers |
|---|---|---|
| PaymentInstructions.UnitTests | 256 | State machine: every transition, attempt limits, lease expiry, inbox lifecycle; validation rules, backoff, every handler path (fakes); Payment Service classification through the real Polly pipeline (timeout → Unknown, no POST retry, GET retried); token caching; the layer rules for every project |
| PaymentInstructions.IntegrationTests | 62 | **Real SQL Server** (Testcontainers): unique indexes, two workers never claiming the same row, row-version conflicts, audit + outbox in one save, archiving only finished rows, views; status API security (401/403/audience/expiry); **end to end with SQL Server and the real mock**: P-12345 timeout, duplicate activation, never received, retry limit, rejection published |
| MockPaymentService.Tests | 46 | Idempotency by key, every fault mode, token checks |
| Gateway.Tests | 27 | Token and scope checks (read vs review), forwarding, rate limiting |

Line coverage: Domain code 98.5%, Application code 85.7%. Alert rules have `promtool` tests:
```bash
docker run --rm -v "$PWD/monitoring/prometheus:/rules" --entrypoint promtool quay.io/prometheus/prometheus:v3.5.0 test rules /rules/tests/alerts_test.yml
```

The integration tests need Docker. If Docker Hub can't be reached (Testcontainers pulls its clean-up helper from there), set `TESTCONTAINERS_RYUK_DISABLED=true`.

## Where to find things

The design follows the TFG Payment Processor. If you know that codebase, these are the same places:

| Looking for | File |
|---|---|
| HTTP resilience (retry, circuit breaker, timeout) | `Application.HttpService/Extensions/ServiceCollectionExtensions.cs` (`AddResilientHttpClient`) |
| Payment Service settings for that pipeline | `Application.Thirdparty.PaymentApi/Extensions/ServiceCollectionExtensions.cs` (`AddPaymentClient`) |
| How a Payment Service client is created | `Application.Thirdparty.PaymentApi/PaymentClientFactory.cs` (`IPaymentClientFactory.Create()`) |
| How each HTTP answer is classified (paid, refused, not sent, unknown) | `Application.Thirdparty.PaymentApi/Clients/PaymentClient.cs` |
| Getting and caching the Keycloak token | `Application.Authentication/Clients/AuthenticationClient.cs` |
| Unit of work and its factory | `Domain.UnitOfWork/`, `Infrastructure.Persistence/UnitOfWork/` |
| Where everything is wired | `Presentation.Api/Dependencies/DependencyRegistration.cs` |

One deliberate difference from TFG's `Tfg.Http.ResilientClient`: only GET is retried. TFG retries any request on a 5xx, but a retried payment POST could pay twice; a resend is decided by the workflow after the Unknown state is saved.

## Repository layout

The projects follow the TFG layout: each project has one job, and its name says what it is.

```
src/
  Domain (no dependencies outside .NET)
  PaymentInstructions.Domain.Entities/       one class per table: PaymentInstruction (state machine), InboxMessage, OutboxMessage,
                                             PaymentInstructionAudit, status lookups; Enums/, Exceptions/
  PaymentInstructions.Domain.Models/         data passed between layers: submission, outcomes, eligibility, query views
  PaymentInstructions.Domain.Interfaces/     ports to the outside: Payment Service, eligibility, event publisher, randomness
  PaymentInstructions.Domain.Repository/     repository interfaces: instructions, inbox, outbox, archive, references, reads
  PaymentInstructions.Domain.UnitOfWork/     IPaymentInstructionsUnitOfWork (exposes the repositories), IUnitOfWorkFactory
  PaymentInstructions.Domain.Observability/  metric definitions, outcome labels, worker names

  Application (business logic; never references Infrastructure)
  PaymentInstructions.Application.Events/        Kafka contracts: V1/Consumed (AnnuityActivatedV1), V1/Produced (status, rejection)
  PaymentInstructions.Application.Handlers/      Kafka/Consumers/AnnuityActivatedHandler: saves an activation to the inbox
  PaymentInstructions.Application.Service/       Handlers/: create instruction, submit, reconcile, publish outbox, archive
  PaymentInstructions.Application.BackgroundJobs/ the workers (hosted services) that run those handlers on a schedule
  PaymentInstructions.Application.Validators/    FluentValidation rules for the activation event
  PaymentInstructions.Application.Models/        Configuration/: every options class
  PaymentInstructions.Application.Constants/     identifier patterns, frequency codes, health-check tags
  PaymentInstructions.Application.Helpers/       activation JSON parsing, retry backoff
  PaymentInstructions.Application.HttpService/   resilient HTTP: AddResilientHttpClient (retry GET only, circuit breaker,
                                                 timeout), IResilientHttpClientFactory, Clients/Base/ApiClientBase
  PaymentInstructions.Application.Authentication/ OAuth2 client credentials: IAuthenticationClient, Clients/AuthenticationClient
  PaymentInstructions.Application.Thirdparty.PaymentApi/     IPaymentClientFactory -> Clients/PaymentClient, Request/V1, Response/V1
  PaymentInstructions.Application.Thirdparty.EligibilityApi/ the eligibility stub

  Infrastructure (technology)
  PaymentInstructions.Infrastructure.Persistence/  EF Core: Context/, Mappings/, Repositories/, UnitOfWork/, Sql/, Migrations/
  PaymentInstructions.Infrastructure.Kafka/        producer, the annuity-activated consumer (hosted service), health check
  PaymentInstructions.Infrastructure.Observability/ Prometheus metrics
  PaymentInstructions.Infrastructure.Vault/        VAULT:path:key configuration resolution

  Presentation
  PaymentInstructions.Presentation.Api/  Program, Dependencies/ (wiring), Endpoints/ (status API, health), Security/

  PaymentInstructions.Migrator/          one-off: migrations + least-privilege app login
  MockPaymentService/                    the unreliable Payment Service, with fault injection
  Gateway/                               YARP: token, scope and rate limit
tests/
  PaymentInstructions.UnitTests/         folders mirror the source projects (Domain.Entities/, Application.Service/Handlers/, ...)
  PaymentInstructions.IntegrationTests/  real SQL Server (Testcontainers) and end to end with the real mock
  MockPaymentService.Tests/, Gateway.Tests/
deploy/                                Kafka (SASL, ACLs, topics), Keycloak realm, Vault seed
monitoring/prometheus/                 scrape config, alert rules, promtool tests
scripts/                               demo helpers
docs/                                  architecture and build plan
```

## Deliberately simplified

Vault runs in dev mode. Kafka uses SASL/PLAIN on a single broker. Traffic inside the Docker network is plain HTTP. Eligibility is stubbed: every annuity is eligible except `ANN-200001` (suspended), `ANN-404404` (unknown) and `ANN-503503` (eligibility service down). The mock keeps payments in memory. Each simplification has its production counterpart in [docs/architecture.md § 11.5 and § 16](docs/architecture.md#16-engineering-judgement).
