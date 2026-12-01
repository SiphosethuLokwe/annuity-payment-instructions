#!/usr/bin/env bash
# Scenario D: the Payment Service refuses the payment (bad bank account). Failed, never retried.
#   scripts/scenarios/d-payment-rejected.sh
source "$(dirname "$0")/_scenario.sh"

title "D. Payment Service rejects it"
mock_mode reject
ANNUITY="$(random_annuity)"
publish "$ANNUITY" "$(activation_json "$ANNUITY")"

steps \
  "activation consumer| saved to the inbox.| $BP_CONSUMER" \
  "instruction creator| instruction created as Pending.| $BP_CREATOR" \
  "instruction submitter| POST -> 422 INVALID_BANK_ACCOUNT -> Failed. Not retried: the same request would get the same answer.| $BP_SUBMITTER (then PaymentServiceClient.ClassifySubmissionAsync, the 400/422 branch)" \
  "outbox publisher| status events Pending, Submitting, Failed.| $BP_PUBLISHER"
