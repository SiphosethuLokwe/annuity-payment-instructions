#!/usr/bin/env bash
# Scenario B, the case study: the Payment Service pays, but the answer is lost (timeout). Must NOT be resent.
#   scripts/scenarios/b-response-lost-p12345.sh
source "$(dirname "$0")/_scenario.sh"

title "B. Processed, but the response is lost (the P-12345 case)"
mock_mode process-then-timeout
ANNUITY="$(random_annuity)"
publish "$ANNUITY" "$(activation_json "$ANNUITY")"

steps \
  "activation consumer| saved to the inbox.| $BP_CONSUMER" \
  "instruction creator| instruction created as Pending.| $BP_CREATOR" \
  "instruction submitter| the mock PAYS, then holds the answer 10 s; our 5 s timeout fires -> Unknown (TIMEOUT). Not resent.| $BP_SUBMITTER (then PaymentServiceClient.SendSubmissionAsync, the TimeoutRejectedException catch)" \
  "instruction reconciler| about 10 s later: GET /payments/P-xxxxx -> 200 Succeeded -> Succeeded. No second POST.| $BP_RECONCILER" \
  "outbox publisher| status events Pending, Submitting, Unknown, Succeeded.| $BP_PUBLISHER"
echo
echo "Proof it was paid once:  scripts/mock-behaviour.sh payments   ->  requestsReceived 1, executions 1"
