#!/usr/bin/env bash
# Scenario G: a second, different activation for an annuity that already has an instruction. Rejected: ActiveInstructionExists.
#   scripts/scenarios/g-active-instruction-exists.sh
source "$(dirname "$0")/_scenario.sh"

title "G. Annuity already has an active instruction"
mock_mode
ANNUITY="$(random_annuity)"
publish "$ANNUITY" "$(activation_json "$ANNUITY")"
publish "$ANNUITY" "$(activation_json "$ANNUITY")"
echo "(two different events, same annuity)"

steps \
  "activation consumer| both messages saved to the inbox (different eventIds, so not duplicates).| $BP_CONSUMER" \
  "instruction creator| the first creates the instruction. The second finds a live instruction for the annuity -> moved to RejectedInboxMessage with ActiveInstructionExists.| $BP_CREATOR (then CreateInstructionFromInboxHandler.RejectInboxMessageAsync)" \
  "outbox publisher| the instruction's status event and a rejection event on the rejections topic.| $BP_PUBLISHER"
