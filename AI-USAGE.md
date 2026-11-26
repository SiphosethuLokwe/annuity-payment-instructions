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

## What the AI did

- Drafted the architecture document and diagrams from those decisions, and rewrote them as the decisions changed.
- Wrote the code and the tests, test first and layer by layer: domain, application, infrastructure, host. A helper agent built the mock Payment Service and the gateway against a contract I reviewed.
- Wrote the Docker Compose set-up: Kafka with SASL and ACLs, the Keycloak realm, the Vault seed with per-application tokens, and the migrator.

## How it was checked

- **282 automated tests**, including integration tests against a real SQL Server container and end-to-end tests with the real mock Payment Service. Domain line coverage is 98.5%; Application is 85.7%.
- **The full stack was run with `docker compose up`.** Each scenario was checked live: the normal flow, the P-12345 timeout (the mock shows exactly one executed payment), a duplicate event, a malformed message, a suspended annuity, a call with no token (401), and a Kafka ACL denial.
- Problems found while running it were fixed and are visible in the history. For example: SqlClient doesn't support invariant globalization; T-SQL uses `GRANT ... ON OBJECT::` for a sequence; a `/bin/sh` health check can't use `/dev/tcp`; the Kafka data volume needed a path the `kafka` user can write to.

## What I can explain without the AI

- Why a timeout becomes `Unknown`, and why only the reconciliation worker may turn it back into `Pending`.
- Why the reference is the idempotency key on every attempt, and why POST is never retried in-process.
- How `UPDLOCK, READPAST` and the row version stop two workers sending one instruction.
- Why the inbox retention must be longer than the Kafka topic retention.
- Why the audit row and the outbox event are written inside the same `SaveChanges` as the status change.
- How the gateway and the service both validate the token, and what each Vault token can read.
