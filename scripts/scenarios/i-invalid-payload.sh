#!/usr/bin/env bash
# Scenario I: valid JSON that fails validation (negative amount). Rejected: InvalidPayload.
#   scripts/scenarios/i-invalid-payload.sh
source "$(dirname "$0")/_scenario.sh"

title "I. Invalid payload"
ANNUITY="$(random_annuity)"
publish "$ANNUITY" "$(activation_json "$ANNUITY" "$(new_uuid)" -50)"

steps \
  "activation consumer| saved to the inbox.| $BP_CONSUMER" \
  "instruction creator| AnnuityActivatedV1Validator fails it -> RejectedInboxMessage, InvalidPayload, detail 'paymentAmount must be greater than zero.'| $BP_CREATOR (then AnnuityActivatedV1Validator)" \
  "outbox publisher| a rejection event.| $BP_PUBLISHER"
