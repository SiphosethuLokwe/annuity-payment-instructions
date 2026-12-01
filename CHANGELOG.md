# Changelog

All notable changes to this project are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Added
- Every inconclusive status check is recorded in the new append-only `PaymentInstructionStatusCheck` table (attempt, outcome code, actor, trace id), with the view `vw_PaymentInstructionStatusCheck`. These checks change no status, so they used to leave no trace in the database.
- Trace context now runs end to end. The activation's W3C `traceparent` Kafka header is kept on the inbox row and the instruction (new `TraceParent` columns, archive tables included); creation, submission and reconciliation each run in a span parented on it, so all audit rows of one instruction share one trace id. Outbox rows store the `traceparent` of their change and the publisher sends it as a header. Migration `AddStatusChecksAndTraceContext`.

### Changed
- The outbox publisher runs in a transaction that holds the SQL Server application lock `PaymentInstructions.OutboxPublisher`, so only one replica publishes at a time and events for one instruction cannot overtake each other. A replica that cannot take the lock skips the run.
- Renamed the submission and reconciliation workers to `InstructionSubmitterWorker` and `InstructionReconcilerWorker`, so every worker is named after what it does (instruction creator, submitter, reconciler). The worker names, which are also the audit actor and the `worker` metrics label, are now `instruction-submitter` and `instruction-reconciler`; audit rows written earlier keep the old names.
- The inbox no longer carries rejection state: `InboxMessage.Reject` returns the `RejectedInboxMessage` to move, the `Rejected` inbox status (3) and the `RejectionReasonCode` / `RejectionDetail` columns are removed from `InboxMessage`, `archive.InboxMessage` and `vw_InboxMessage`, and the rejection event is written from the new `RejectedInboxMessage` row. The inbox has three states: Received, Processed, Failed. The migration moves rejected rows already archived to `archive.RejectedInboxMessage`.
- Script SQL now stops with a non-zero exit code when a statement fails (`sqlcmd -b`), instead of printing the error and carrying on.
- The inbox repository only stages changes, like every other repository: the consumer saves new messages through the unit of work, and the instruction creator claims inbox rows inside a unit-of-work transaction (the same pattern as the submission and reconciliation claims). A unique-index violation is now reported as `DuplicateKeyException`; `ConcurrencyConflictException` means a row-version clash only.
- A rejected activation (malformed, invalid, not eligible, already active) moves out of `InboxMessage` into a new `RejectedInboxMessage` table in the same save as its rejection event, so the inbox only holds work in progress. The new table keeps the payload and reason, blocks redeliveries by `EventId` and Kafka position, is archived nightly to `archive.RejectedInboxMessage`, and has the view `vw_RejectedInboxMessage`. The migration moves existing rejected rows.
- Restructured the solution to the TFG project layout: Domain (Entities, Models, Interfaces, Repository, UnitOfWork, Observability), Application (Events, Handlers, Service, BackgroundJobs, Validators, Models, Constants, Helpers, Authentication, Thirdparty.PaymentApi, Thirdparty.EligibilityApi), Infrastructure (Persistence, Kafka, Observability, Vault) and Presentation.Api. Each project registers its own services. Tests are now one unit and one integration project whose folders mirror the source projects. No behaviour change.
- Renamed handler and worker methods to say what they do, e.g. `ProcessOneAsync` → `ValidateAndCreateInstructionAsync`, `SubmitOneAsync` → `SendToPaymentServiceAsync`, `ReconcileOneAsync` → `CheckStatusWithPaymentServiceAsync`, `HandleAsync` → `SaveToInboxAsync`.
- The Migrator reads `appsettings.json` from its own folder, whichever folder it is started from.

### Fixed
- A success from the Payment Service without a payment id is no longer recorded as `Succeeded` with the outcome code (`OK`) as its payment id. On submission it becomes `Unknown`; on reconciliation it counts as an inconclusive check (`MISSING_PAYMENT_ID`).
- The design no longer claims Grafana is in the observability profile (it never was), the inbox lifecycle and alerting text no longer mention a `Rejected` inbox status, and the `InboxMessagesRejectedOrFailed` alert points to `vw_RejectedInboxMessage` for rejections.
- The OAuth token provider asks `IHttpClientFactory` for a client on every token request instead of keeping one client for the life of the process, so the factory can rotate its connection handlers and a moved identity provider (new IP behind the same DNS name) is picked up.

### Added
- `docs/how-it-works.html`: questions and answers on what happens when a rejected annuity sends a new event, what goes in the outbox and who writes it, why processing uses one transaction per save but two around the Payment Service call, and why the workers are named instruction submitter and reconciler.
- `docs/how-it-works.html` section 15: every payload in the system (activation event, payment request and each possible response, status lookup, status and rejection events, status API and errors, mock admin), following P-12345 end to end, taken from the contract classes.
- `docs/how-it-works.html`: how the inbox-retention rule is enforced (startup validation and a check in every archive run, and its limitation), why processed messages stay in the inbox with three options and a recommendation, and why Kafka was chosen over a REST call, Service Bus or a batch file.
- `docs/how-it-works.html` section 14: a timed 15-minute walkthrough of the brief, bullet by bullet, with what to say and the class, method and line to open for each, plus a pre-call checklist.
- `docs/how-it-works.html`: a question and answer on why the inbox is keyed on `EventId` and instructions carry a separate `Reference`, rather than a natural key of annuity id and bank account.
- `docs/how-it-works.html` now explains every retry layer by layer (business retries in the jobs versus technical retries in memory, with limits, waits and files), gives each pattern its location in the code and the alternative that was turned down, maps every step to its class and file, answers the brief item by item with what can be proved live or by test, and has 43 likely interview questions with answers.
- `docs/case-study-response.md`: the answers to the brief in its own order (design, working code, the P-12345 problem, production readiness, engineering judgement, assumptions), each pointing to the code and the tests that prove it, plus the walkthrough and demo plan.
- `AI-USAGE.md` records where AI output was changed or rejected, and the current test counts.
- `docker-compose.debug.yml` points the gateway at the service running in Visual Studio, and `docs/manual-test-scenarios.md` gives one Kafka UI message per scenario with what to expect and where to look.
- `docs/how-it-works.html`: a plain-language walk-through of the flow, the six background jobs, every scenario, duplicates and idempotency, retries, concurrency, database rules and the patterns used.
- `scripts/reset-data.sh`: empties the working and archive tables in one transaction, resets identity counters and the payment reference sequence, and clears the mock Payment Service's payments and queued behaviour. Lookup tables and migration history are kept. Asks first unless given `-y`.
- Visual Studio launch profiles (`Debug against docker compose`) for the API and the Migrator, and Vault keys with `localhost` connection strings, so the service can be debugged against the compose infrastructure.
- Architecture design (version 2): Kafka in with an inbox, outbox for status events, archiving, status lookup tables, security with Keycloak, Vault and a gateway.
- Domain model: the payment instruction state machine with attempt limits and a submission lease, and the inbox message lifecycle.
- Application layer: activation contract and validation; handlers for storing activations, creating instructions, submitting, reconciling, publishing the outbox and archiving; capped exponential backoff with jitter.
- SQL Server persistence: EF Core migrations, status lookup tables, filtered unique and work-queue indexes, `UPDLOCK, READPAST` claims, a row version, audit and outbox rows written in the same save, an archive schema and SSMS views.
- Payment Service client: classifies every outcome (a timeout is Unknown) and uses a resilience pipeline with no POST retries; OAuth2 client-credentials token client.
- Vault `VAULT:path:key` configuration resolution; Kafka producer and consumer (offset stored only after the inbox save); Prometheus metrics; health checks; OpenTelemetry tracing.
- Status API (`GET`) secured with JWT and scope checks; YARP gateway; mock Payment Service with fault injection.
- Docker Compose: SQL Server, Vault (per-application tokens), Keycloak realm, Kafka with SASL and ACLs, Kafka UI, migrator, and an optional observability profile.
- Prometheus alert rules with `promtool` tests; demo scripts.
