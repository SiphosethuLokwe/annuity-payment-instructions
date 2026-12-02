#!/usr/bin/env bash
# Scenario A: a normal payment, from Kafka message to Succeeded.
#   scripts/scenarios/a-normal-payment.sh
source "$(dirname "$0")/_scenario.sh"

title "A. Normal payment"
mock_mode
ANNUITY="$(random_annuity)"
publish "$ANNUITY" "$(activation_json "$ANNUITY")"

steps \
  "activation consumer| the message is saved to the inbox (Received), then the Kafka offset is stored.| $BP_CONSUMER" \
  "instruction creator| validated, eligibility checked, instruction P-xxxxx created as Pending; audit + outbox row in the same save.| $BP_CREATOR" \
  "instruction submitter| claimed (Submitting, 30 s lease), lease renewed, POST /payments -> 200 -> Succeeded.| $BP_SUBMITTER" \
  "outbox publisher| the three status events (Pending, Submitting, Succeeded) go to Kafka, in order.| $BP_PUBLISHER"
