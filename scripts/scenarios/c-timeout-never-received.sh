#!/usr/bin/env bash
# Scenario C: times out and was never processed. The status check says 404, so it is resent with the same reference.
#   scripts/scenarios/c-timeout-never-received.sh
source "$(dirname "$0")/_scenario.sh"

title "C. Timed out, never received"
mock_mode slow
ANNUITY="$(random_annuity)"
publish "$ANNUITY" "$(activation_json "$ANNUITY")"

steps \
  "activation consumer| saved to the inbox.| $BP_CONSUMER" \
  "instruction creator| instruction created as Pending.| $BP_CREATOR" \
  "instruction submitter| the mock does nothing and answers late; our timeout fires -> Unknown (TIMEOUT).| $BP_SUBMITTER" \
  "instruction reconciler| GET /payments/P-xxxxx -> 404 (never received) -> back to Pending, due now.| $BP_RECONCILER (then PaymentInstruction.MarkNotReceivedByPaymentService)" \
  "instruction submitter| sent again with the SAME reference (same Idempotency-Key) -> Succeeded, submissionAttempts 2.| $BP_SUBMITTER" \
  "outbox publisher| status events for every step.| $BP_PUBLISHER"
