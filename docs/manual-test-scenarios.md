# Manual test: one message per scenario

Produce each message in **Kafka UI**, step through the service in **Visual Studio**, and read the result in **SSMS**, **Kafka UI** and through the **gateway**.

## 1. Set up (once)

1. Start the infrastructure, stop the containerised service, and point the gateway at Visual Studio:
   ```bash
   docker compose up -d
   docker compose stop payment-instructions
   docker compose -f docker-compose.yml -f docker-compose.debug.yml up -d --no-deps gateway
   ```
2. In Visual Studio, start `PaymentInstructions.Presentation.Api` with the launch profile **Debug against docker compose** (it listens on `http://localhost:5080`). Breakpoints, in the order the code runs:

   | Step | Breakpoint |
   |---|---|
   | Kafka message arrives | `Infrastructure.Kafka/Consumers/ActivationConsumerWorker.SaveToInboxThenStoreOffsetAsync` |
   | Saved to the inbox | `Application.Handlers/Kafka/Consumers/AnnuityActivatedHandler.SaveToInboxAsync` |
   | Validated, eligibility, instruction created or rejected | `Application.Service/Handlers/CreateInstructionFromInboxHandler.ValidateAndCreateInstructionAsync` |
   | Audit + outbox rows added to the save | `Infrastructure.Persistence/Context/PaymentInstructionsDbContext.SaveChangesAsync` |
   | Sent to the Payment Service | `Application.Service/Handlers/SubmitDueInstructionsHandler.SendToPaymentServiceAsync` |
   | Outcome classified (timeout → Unknown) | `Application.Thirdparty.PaymentApi/Clients/PaymentServiceClient` |
   | Status check after Unknown | `Application.Service/Handlers/ReconcileInstructionsHandler.CheckStatusWithPaymentServiceAsync` |
   | Status event published | `Application.Service/Handlers/PublishOutboxHandler.PublishUnsentEventsAsync` |

   Workers poll every second, so a breakpoint pauses only that worker; the others keep running.

3. Where to look:

   | What | Where |
   |---|---|
   | Produce a message | Kafka UI http://localhost:8085 → Topics → `annuities.activated.v1` → **Produce Message** |
   | Status events (push) | Kafka UI → `annuities.payment-instruction-status.v1` → Messages |
   | Rejection events | Kafka UI → `annuities.payment-instruction-rejections.v1` → Messages |
   | Data | SSMS `localhost,14333` (sa / `Dev_Sa_Passw0rd!`, trust server certificate): `vw_InboxMessage`, `vw_RejectedInboxMessage`, `vw_PaymentInstruction`, `vw_PaymentInstructionAudit`, `OutboxMessage` |
   | Status through the gateway (pull) | `scripts/status.sh ANN-600001`, or Postman (below) |
   | What the Payment Service actually paid | http://localhost:8090/admin/payments (`requestsReceived` vs `executions`) |

   **Postman, through the gateway:**
   - Token: `POST http://localhost:8180/realms/annuities/protocol/openid-connect/token`, body `x-www-form-urlencoded`: `grant_type=client_credentials`, `client_id=payment-status-reader`, `client_secret=dev-payment-status-reader-secret`.
   - Status: `GET http://localhost:8080/api/v1/payment-instructions?annuityId=ANN-600001` with `Authorization: Bearer <access_token>`.
   - History: `GET http://localhost:8080/api/v1/payment-instructions/{id}/history` (the `id` from the status call).
   - Without the header: `401` from the gateway.

## 2. Or: one script per scenario (VS Code terminal)

Instead of pasting JSON into Kafka UI, run the scenario's script in the VS Code terminal (Git Bash). It sets the mock Payment Service, publishes the message(s) with a new eventId and a new annuity id (so you can run it again without a reset), and prints which `Debug: <job> only` profile to run next, in order, with what you should see and where to break.

| Scenario | Script |
|---|---|
| A. Normal payment | `scripts/scenarios/a-normal-payment.sh` |
| B. Processed, response lost (P-12345) | `scripts/scenarios/b-response-lost-p12345.sh` |
| C. Timed out, never received | `scripts/scenarios/c-timeout-never-received.sh` |
| D. Payment Service rejects it | `scripts/scenarios/d-payment-rejected.sh` |
| E. Payment Service down, then ManualReview | `scripts/scenarios/e-payment-service-down.sh` |
| F. Duplicate event | `scripts/scenarios/f-duplicate-event.sh` |
| G. Annuity already has an active instruction | `scripts/scenarios/g-active-instruction-exists.sh` |
| H. Malformed message | `scripts/scenarios/h-malformed-message.sh` |
| I. Invalid payload | `scripts/scenarios/i-invalid-payload.sh` |
| J. Unsupported schema version | `scripts/scenarios/j-unsupported-schema.sh` |
| K. Not eligible (suspended) | `scripts/scenarios/k-not-eligible.sh` |
| L. Annuity unknown | `scripts/scenarios/l-annuity-unknown.sh` |
| M. Eligibility service unavailable | `scripts/scenarios/m-eligibility-unavailable.sh` |

Start from a clean database with `scripts/reset-data.sh -y` if you want the first instruction to be P-12345. Messages wait in Kafka, and rows wait in the database between jobs, so you can publish first and start the profiles afterwards.

## 3. Producing in Kafka UI

Topics → `annuities.activated.v1` → **Produce Message**:
- **Key:** the annuity id (e.g. `ANN-600001`). Key and value serde: **String**. Leave the partition empty.
- **Value:** the JSON below, exactly as shown. Every scenario uses its own `eventId` and annuity id, so they don't affect each other.

Mock Payment Service behaviour is set **before** producing (it applies to the next calls only):
```bash
scripts/mock-behaviour.sh process-then-timeout       # or: curl -X POST http://localhost:8090/admin/behaviour -H "Content-Type: application/json" -d '{"mode":"process-then-timeout","count":1}'
scripts/mock-behaviour.sh clear                      # back to normal
```

## 4. Scenarios

### A. Normal payment
Mock: normal (`scripts/mock-behaviour.sh clear`). Key `ANN-600001`:
```json
{"eventId":"bd2a2d58-a842-45ee-b401-e32d6b4632e5","eventType":"AnnuityActivated","schemaVersion":1,"occurredAt":"2026-11-26T10:00:00Z","annuityId":"ANN-600001","clientId":"C-78456","paymentAmount":18500.00,"paymentFrequency":"MONTHLY","paymentDay":25,"bankAccountId":"BA-4598"}
```
Expect: inbox `Processed`; instruction **Succeeded**; audit `Pending → Submitting → Succeeded`; three events on the status topic.

### B. The case study: processed, but the response is lost (P-12345)
Mock: `scripts/mock-behaviour.sh process-then-timeout`. Key `ANN-600002`:
```json
{"eventId":"83fc8a79-6dad-4ae9-b149-b749b6f940fb","eventType":"AnnuityActivated","schemaVersion":1,"occurredAt":"2026-11-26T10:00:00Z","annuityId":"ANN-600002","clientId":"C-78456","paymentAmount":18500.00,"paymentFrequency":"MONTHLY","paymentDay":25,"bankAccountId":"BA-4598"}
```
Expect: the mock pays, then answers after our 5 s timeout → **Unknown** (`TIMEOUT`), **not** resent. About 10 s later the instruction reconciler asks for the status → **Succeeded**. Mock admin: `requestsReceived 1, executions 1`, paid exactly once.

### C. Timed out and never received
Mock: `scripts/mock-behaviour.sh slow`. Key `ANN-600003`:
```json
{"eventId":"b99aa4e1-3beb-4107-af9a-641d052a5125","eventType":"AnnuityActivated","schemaVersion":1,"occurredAt":"2026-11-26T10:00:00Z","annuityId":"ANN-600003","clientId":"C-78456","paymentAmount":18500.00,"paymentFrequency":"MONTHLY","paymentDay":25,"bankAccountId":"BA-4598"}
```
Expect: **Unknown** → status check says "not found" → **Pending** → resent with the **same reference** → **Succeeded**, `submissionAttempts 2`. Mock: one execution.

### D. Payment Service rejects it
Mock: `scripts/mock-behaviour.sh reject`. Key `ANN-600004`:
```json
{"eventId":"37b34cd1-b85d-4f42-b369-d62633583776","eventType":"AnnuityActivated","schemaVersion":1,"occurredAt":"2026-11-26T10:00:00Z","annuityId":"ANN-600004","clientId":"C-78456","paymentAmount":18500.00,"paymentFrequency":"MONTHLY","paymentDay":25,"bankAccountId":"BA-4598"}
```
Expect: **Failed** with the mock's reason code; never retried (a business rejection won't change on retry).

### E. Payment Service down: no endless retries
Mock: `scripts/mock-behaviour.sh unavailable 5`. Key `ANN-600005`:
```json
{"eventId":"57558f55-2cda-4d7b-8054-c85d7dc46dac","eventType":"AnnuityActivated","schemaVersion":1,"occurredAt":"2026-11-26T10:00:00Z","annuityId":"ANN-600005","clientId":"C-78456","paymentAmount":18500.00,"paymentFrequency":"MONTHLY","paymentDay":25,"bankAccountId":"BA-4598"}
```
Expect: back to **Pending** after each 503, waiting about 10 s, 20 s, 40 s, 80 s (watch `NextAttemptAtUtc`); after the 5th attempt **ManualReview** (about 2.5 minutes in total).

### F. Duplicate event
Produce **scenario A's message again, unchanged** (same `eventId`).
Expect: no new inbox row, no new instruction; the log says it was already received. Kafka offset is stored as normal.

### G. Annuity already has an active instruction
Mock: normal. Key `ANN-600001` (a **new** eventId for the annuity from A):
```json
{"eventId":"3e938ca7-6ed0-4747-b13d-b4cba83ef0e7","eventType":"AnnuityActivated","schemaVersion":1,"occurredAt":"2026-11-26T10:00:00Z","annuityId":"ANN-600001","clientId":"C-78456","paymentAmount":18500.00,"paymentFrequency":"MONTHLY","paymentDay":25,"bankAccountId":"BA-4598"}
```
Expect: moved to `vw_RejectedInboxMessage` with **ActiveInstructionExists**; a rejection event on the rejections topic.

### H. Malformed message
Key `ANN-600008`, value (not JSON):
```
{not json at all
```
Expect: still saved (nothing is lost), then moved to `vw_RejectedInboxMessage` with **MalformedPayload**; rejection event published.

### I. Invalid payload (fails validation)
Key `ANN-600009`:
```json
{"eventId":"ffdc384b-b052-4f6a-a3b6-e2abbc8bba62","eventType":"AnnuityActivated","schemaVersion":1,"occurredAt":"2026-11-26T10:00:00Z","annuityId":"ANN-600009","clientId":"C-78456","paymentAmount":-50,"paymentFrequency":"MONTHLY","paymentDay":25,"bankAccountId":"BA-4598"}
```
Expect: **InvalidPayload**, detail `PaymentAmount: paymentAmount must be greater than zero.`

### J. Unsupported schema version
Key `ANN-600010`:
```json
{"eventId":"df8c8be5-1170-4cf2-95cb-da6b3684e6a6","eventType":"AnnuityActivated","schemaVersion":2,"occurredAt":"2026-11-26T10:00:00Z","annuityId":"ANN-600010","clientId":"C-78456","paymentAmount":18500.00,"paymentFrequency":"MONTHLY","paymentDay":25,"bankAccountId":"BA-4598"}
```
Expect: **UnsupportedSchemaVersion**.

### K. Annuity not eligible (suspended)
Key `ANN-200001`:
```json
{"eventId":"883ccc73-98c2-4f0b-a0a5-e972621ee193","eventType":"AnnuityActivated","schemaVersion":1,"occurredAt":"2026-11-26T10:00:00Z","annuityId":"ANN-200001","clientId":"C-78456","paymentAmount":18500.00,"paymentFrequency":"MONTHLY","paymentDay":25,"bankAccountId":"BA-4598"}
```
Expect: **NotEligible** ("Annuity is suspended."). If ANN-200001 was already rejected earlier with this eventId, use a new eventId.

### L. Annuity unknown to the annuity system
Key `ANN-404404`:
```json
{"eventId":"5d2b02b4-7aab-425c-af46-97309bde163b","eventType":"AnnuityActivated","schemaVersion":1,"occurredAt":"2026-11-26T10:00:00Z","annuityId":"ANN-404404","clientId":"C-78456","paymentAmount":18500.00,"paymentFrequency":"MONTHLY","paymentDay":25,"bankAccountId":"BA-4598"}
```
Expect: **AnnuityNotFound**.

### M. Eligibility service unavailable
Key `ANN-503503`:
```json
{"eventId":"79313488-f0dc-4382-8757-46c586a4ed65","eventType":"AnnuityActivated","schemaVersion":1,"occurredAt":"2026-11-26T10:00:00Z","annuityId":"ANN-503503","clientId":"C-78456","paymentAmount":18500.00,"paymentFrequency":"MONTHLY","paymentDay":25,"bankAccountId":"BA-4598"}
```
Expect: **not** rejected. It stays `Received` in `vw_InboxMessage`; `ProcessingAttempts` goes up with growing waits; after 5 attempts the inbox row is **Failed** (`ELIGIBILITY_UNAVAILABLE`) for a person to resolve (about 2.5 minutes).

## 5. Back to normal
```bash
scripts/mock-behaviour.sh clear
docker compose up -d payment-instructions gateway      # the gateway goes back to the container
```
