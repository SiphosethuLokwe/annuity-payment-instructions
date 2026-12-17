# Build plan

| | |
|---|---|
| Design | [architecture.md](architecture.md), version 2 |
| Due | Monday 2026-11-30 |
| Approach | Test first (red, green, refactor). Each `[IMPL]` task has its `[TEST]` task written first. |

**Entry point:** an `AnnuityActivated` message on `annuities.activated.v1`.
**Done when:** `docker compose up` runs the whole solution; a published activation becomes a `Succeeded` instruction visible in SSMS and in Kafka UI; the P-12345 timeout scenario is demonstrated by an automated test and live through the mock's fault modes; every test passes.
**Out of scope:** the `ManualReview` operator UI, real eligibility integration, yearly audit archiving, partitioning (all documented as next steps).

## Status (2026-11-26, morning)
All phases 0–7 are built. 282 tests pass. The full stack was run with `docker compose up`, and these were checked live: the normal flow, the P-12345 timeout, timed out and never received, a duplicate event, a malformed message, a suspended annuity, the gateway's 401/200, and a Kafka ACL denial. Changes from the plan:
- **Kafka SASL + ACLs worked** (Strimzi Kafka 4.3 image, KRaft), so the fallback wasn't needed.
- **Vault gives each application its own token** with a read-only policy for its path (more than the plan asked for).
- **Docker Hub isn't used:** this machine's Docker Hub login token has expired, so every image comes from MCR, Quay, GHCR or ECR. Testcontainers needs `TESTCONTAINERS_RYUK_DISABLED=true` here for the same reason.
- **Some tests were written alongside the code rather than strictly before it** (infrastructure and host).
- **Restructured to the TFG project layout** (2026-11-26): one project per responsibility (Domain.Entities, Application.Service, Application.BackgroundJobs, Infrastructure.Persistence, Presentation.Api, ...), one unit and one integration test project. No behaviour changed; every test was kept.

## Solution layout
```
src/
  Domain (no dependencies outside .NET)
  PaymentInstructions.Domain.Entities/       one class per table: PaymentInstruction (state machine), InboxMessage, OutboxMessage,
                                             PaymentInstructionAudit, status lookups; Enums/, Exceptions/
  PaymentInstructions.Domain.Models/         data passed between layers: submission, outcomes, eligibility, query views
  PaymentInstructions.Domain.Interfaces/     ports to the outside: Payment Service, eligibility, event publisher, randomness
  PaymentInstructions.Domain.Repository/     repository interfaces: instructions, inbox, outbox, archive, references, reads
  PaymentInstructions.Domain.UnitOfWork/     IPaymentInstructionsUnitOfWork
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
  PaymentInstructions.Application.Authentication/ OAuth2 client credentials: token provider + token added by the client before each call
  PaymentInstructions.Application.Thirdparty.PaymentApi/     the Payment Service client and its resilience pipeline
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
deploy/   keycloak realm, vault seed, kafka jaas + init
monitoring/prometheus/   alerts.yml + promtool tests
scripts/  publish-activation, get-token, set-mock-behaviour
```

## Tasks

### Phase 0: scaffold
1. [IMPL] Solution, `Directory.Build.props` (nullable, warnings as errors, analyzers), central package versions, `.gitignore`, `.editorconfig`, README/CHANGELOG/AI-USAGE stubs. Done: `dotnet build` is green.
2. [TEST] Architecture tests: Domain references nothing; Application references only Domain; MediatR and FluentAssertions are absent.

### Phase 1: domain
3. [TEST] State machine tests: every allowed transition, every forbidden one throws, `StatusVersion` increases, attempt limits lead to `ManualReview`, lease expiry leads to `Unknown`.
4. [IMPL] `PaymentInstruction` aggregate, status enums with explicit values, recorded transitions.
5. [TEST] Inbox message tests: `Received` → `Processed` / `Rejected` / `Failed`; retry scheduling; rejection records an event.
6. [IMPL] `InboxMessage`, `OutboxMessage`, `PaymentInstructionAudit`.
7. [TEST] Backoff tests: `min(2^attempt × 10 s, 15 min)` plus bounded jitter.
8. [IMPL] `RetryBackoff` (randomness injected).

### Phase 2: application
9. [TEST] Activation validator tests (every rule in architecture 4.1, boundaries).
10. [IMPL] `AnnuityActivatedV1` contract + validator.
11. [TEST] Store-activation handler: saves a new message; a duplicate is reported, not an error.
12. [IMPL] `StoreActivationMessageHandler`.
13. [TEST] Create-instruction handler: valid → instruction; invalid, malformed, not eligible, already active → rejected with the right reason; eligibility down → retried, then `Failed`.
14. [IMPL] `CreateInstructionFromInboxHandler`.
15. [TEST] Submission handler: success, rejection, transient, timeout → `Unknown`, attempts exhausted → `ManualReview`; never resends inside one run.
16. [IMPL] `SubmitDueInstructionsHandler`.
17. [TEST] Reconciliation handler: paid, failed, not found → `Pending`, inconclusive → backoff then `ManualReview`, expired lease → `Unknown`.
18. [IMPL] `ReconcileInstructionsHandler`.
19. [TEST] Outbox publisher: publishes oldest first, marks published, stops at the first failure and keeps order, counts failures.
20. [IMPL] `PublishOutboxHandler`.
21. [TEST] Archive handler: refuses an inbox retention shorter than the Kafka retention; loops batches until done; records counts.
22. [IMPL] `ArchiveFinishedMessagesHandler`.

### Phase 3: infrastructure
23. [IMPL] `PaymentInstructionsDbContext`, configurations, lookup seed, sequence for references, views, archive schema, filtered indexes; first migration.
24. [TEST] SQL Server integration tests (Testcontainers): unique indexes stop duplicates; one active instruction per annuity; claims with `UPDLOCK, READPAST` never hand one row to two workers; status transitions write audit + outbox in the same transaction; archive moves only finished rows; enum values match the lookup tables.
25. [IMPL] Repositories, claim queries, unit of work that turns transitions into audit + outbox rows, archive SQL.
26. [TEST] Payment client tests against a stub handler: 2xx, 4xx, 5xx, timeout → `Unknown`, connection refused → transient, no retry on POST.
27. [IMPL] `PaymentClient` + resilience pipeline, `AuthenticationClient` (cached, refreshed 30 s early) + token added by the client before each call.
28. [TEST] Token provider tests: cached, refreshed early, failure surfaces clearly.
29. [IMPL] Kafka producer (outbox), Vault `VAULT:path:key` configuration resolution, eligibility stub, prometheus-net metrics.

### Phase 4: host
30. [TEST] Status API tests (`WebApplicationFactory`): `401` without a token, `403` with the wrong scope, `200` / `404`, history.
31. [IMPL] Host: activation consumer (offset stored only after save), workers, status API, JWT, health, Serilog, OpenTelemetry.
32. [TEST] End-to-end P-12345 test: real SQL Server, mock Payment Service in process, set to process-then-timeout; assert one payment at the mock and the instruction ends `Succeeded`, with the audit trail `Pending → Submitting → Unknown → Succeeded`.
33. [TEST] Duplicate activation end-to-end: the same event twice → one instruction.

### Phase 5: mock Payment Service and gateway
34. [TEST] Mock tests: idempotency by key, status lookup, every fault mode, token required.
35. [IMPL] `MockPaymentService`.
36. [TEST] Gateway tests: no token → `401`, wrong scope → `403`, valid → forwarded.
37. [IMPL] `Gateway` (YARP).

### Phase 6: run it all
38. [IMPL] `docker-compose.yml`: mssql, db-migrate, kafka (SASL + ACLs), kafka-init, kafka-ui, vault + seed, keycloak + realm, gateway, service, mock; observability profile.
39. [IMPL] Scripts: publish an activation, get a token, set the mock's behaviour.
40. [TEST] Manual run of the demo script from a clean `docker compose up`; record the result in the README.
41. [IMPL] Prometheus alert rules + `promtool` tests.

### Phase 7: hand-in
42. [IMPL] README (run, demo, design summary), AI-USAGE.md, CHANGELOG, assumptions linked.
43. [TEST] Final check: clean clone, `dotnet test`, `docker compose up`, the demo; coverage of Domain + Application at least 80%.

## Risks / dependencies
- **Docker memory (8 GB):** SQL Server, Kafka and Keycloak together are heavy. The observability profile stays optional.
- **Kafka SASL + ACLs in KRaft** is the fiddliest part of Compose. If it blocks, the fallback is to document it and run without ACLs, said plainly in the README. Not a silent gap.
- **Keycloak realm import with secrets from environment variables** must be verified at runtime.
- **EF Core migrations** are used (your personal coding standard) instead of grate (the TFG way). Either can be defended; EF keeps the schema next to the code.
- **Git:** local only, no remote (the brief is confidential). Work happens on `feature/payment-instruction-service` off `development`. Nothing is merged without your OK.
