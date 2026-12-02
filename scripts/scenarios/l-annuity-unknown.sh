#!/usr/bin/env bash
# Scenario L: the annuity system has never heard of the annuity (ANN-404404). Rejected: AnnuityNotFound.
#   scripts/scenarios/l-annuity-unknown.sh
source "$(dirname "$0")/_scenario.sh"

title "L. Annuity unknown to the annuity system"
publish ANN-404404 "$(activation_json ANN-404404)"

steps \
  "activation consumer| saved to the inbox.| $BP_CONSUMER" \
  "instruction creator| the eligibility check says not found -> RejectedInboxMessage, AnnuityNotFound.| $BP_CREATOR (then StubAnnuityEligibilityService)" \
  "outbox publisher| a rejection event.| $BP_PUBLISHER"
