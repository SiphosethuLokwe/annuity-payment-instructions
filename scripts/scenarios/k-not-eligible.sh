#!/usr/bin/env bash
# Scenario K: the annuity is suspended (ANN-200001 in the eligibility stub). Rejected: NotEligible.
#   scripts/scenarios/k-not-eligible.sh
source "$(dirname "$0")/_scenario.sh"

title "K. Annuity not eligible (suspended)"
publish ANN-200001 "$(activation_json ANN-200001)"

steps \
  "activation consumer| saved to the inbox.| $BP_CONSUMER" \
  "instruction creator| the eligibility check says suspended -> RejectedInboxMessage, NotEligible ('Annuity is suspended.').| $BP_CREATOR (then StubAnnuityEligibilityService)" \
  "outbox publisher| a rejection event.| $BP_PUBLISHER"
