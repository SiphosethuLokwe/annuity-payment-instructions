# How AI was used

The brief allows AI tools as long as I can explain everything I submit. This page records what the AI did, what I decided, and how the result was checked.

## Tool

Claude Code (Anthropic), used as a pair programmer in my local repository.

## What I decided

These came from me, often as corrections to the AI's first proposal:

- **Stack:** .NET 10 rather than Java (it's the stack I support in production; the design doc includes a Spring Boot equivalents table), SQL Server so I can inspect the data in SSMS, Kafka, and everything running under Docker Compose.
- **Security is in scope.** The first proposal left authentication out. I required service-to-service security like the model I use at work: each application has its own credentials in Vault, there's a gateway, and a call only goes through with a valid token.
- **Requirement 7 must be visible:** the status is published to a topic for consuming systems.
- **Kafka in, not a POST.** Activation is an event. The service consumes it and saves it to an inbox table before doing anything else, which is the pattern I've built in production.
- **Archiving**, so the inbox and outbox tables stay lean.
- **Status lookup tables** (a `TINYINT` foreign key) rather than status strings.
- **The TFG project layout** (Domain, Application, Infrastructure, Presentation.Api), so anyone who knows that codebase can find things; plain hosted-service workers rather than Hangfire, which I judged overkill here.

## Where I changed or rejected the AI's output

- **Rejection state stored twice.** The AI's version kept a `Rejected` status and rejection columns on the inbox *and* a separate `RejectedInboxMessage` table. Walking through the flow, I saw the redundancy and chose a lean inbox: a rejection is a verdict on the message, so it moves out (the dead-letter table); a failure is retryable, so it stays. The inbox now has three states, and a migration moved the old rows.
- **A branch that didn't match the database.** The AI checked out a branch whose code predated a migration already applied to my local database, and the service I was debugging failed with `Invalid column name 'RejectionReasonCode'`. I caught it from the logs; the branches were rebased and merged so the code and schema match again.
- **The data-reset script.** Its first version didn't set `QUOTED_IDENTIFIER ON` (required to delete from tables with filtered indexes) and the shared SQL helper ignored SQL errors. Both were found when a check that was meant to only parse the SQL actually executed it; the transaction rolled back and nothing was lost. Both are fixed (`sqlcmd -b` now stops every script on an error).
- **Docs ahead of the build.** The design said the observability profile included Grafana, which was never added. I had it corrected rather than leave a claim the demo can't back up.
- **A separate review of the finished build (1 December).** I had a second AI session review the code against the brief and against its own comments, rather than extend it. It found seven issues the build and its tests had missed, because each sat at a seam no single test looked at. A batch of 20 sent at up to 5 s each could outlive its 30 s lease, so two workers could send one instruction. Every 5xx was retried, although a 504 or a 500 can follow a completed payment. ManualReview had no way out except SQL. A "paid" answer without a payment id stored "OK" as the id. Inconclusive status checks left no record. Traces stopped at Kafka. Two replicas would both publish the outbox. I had each one fixed test-first, with a test that fails on the old code (`docs/how-it-works.html` section 16). The lesson I take from it: the agent that builds code trusts the comments it wrote, so review has to be a separate pass that treats every comment as a claim to check.

## What the AI did

- Drafted the architecture document and diagrams from those decisions, and rewrote them as the decisions changed.
- Wrote the code and the tests, test first and layer by layer: domain, application, infrastructure, host. A helper agent built the mock Payment Service and the gateway against a contract I reviewed.
- Wrote the Docker Compose set-up: Kafka with SASL and ACLs, the Keycloak realm, the Vault seed with per-application tokens, and the migrator.

## How it was checked

- **391 automated tests** (256 unit, 62 integration, 46 mock Payment Service, 27 gateway), including integration tests against a real SQL Server container and end-to-end tests with the real mock Payment Service. At the first full build, domain line coverage was 98.5% and Application 85.7%.
- **Alert rules have their own tests** (`promtool test rules`).
- **The full stack was run with `docker compose up`.** Each scenario was checked live: the normal flow, the P-12345 timeout (the mock shows exactly one executed payment), a duplicate event, a malformed message, a suspended annuity, a call with no token (401), and a Kafka ACL denial.
- Problems found while running it were fixed and are visible in the history. For example: SqlClient doesn't support invariant globalization; T-SQL uses `GRANT ... ON OBJECT::` for a sequence; a `/bin/sh` health check can't use `/dev/tcp`; the Kafka data volume needed a path the `kafka` user can write to.

## What I can explain without the AI

- Why a timeout becomes `Unknown`, and why only the instruction reconciler may turn it back into `Pending`.
- Why the reference is the idempotency key on every attempt, and why POST is never retried in-process.
- How `UPDLOCK, READPAST` and the row version stop two workers sending one instruction.
- Why the inbox retention must be longer than the Kafka topic retention.
- Why the audit row and the outbox event are written inside the same `SaveChanges` as the status change.
- How the gateway and the service both validate the token, and what each Vault token can read.
