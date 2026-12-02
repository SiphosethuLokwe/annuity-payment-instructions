#!/usr/bin/env bash
# Scenario H: a message that is not JSON. Kept (nothing is lost), then rejected as MalformedPayload.
#   scripts/scenarios/h-malformed-message.sh
source "$(dirname "$0")/_scenario.sh"

title "H. Malformed message"
ANNUITY="$(random_annuity)"
publish "$ANNUITY" "{not json at all"

steps \
  "activation consumer| saved to the inbox anyway: the consumer never parses, so a bad message can't block the partition.| $BP_CONSUMER" \
  "instruction creator| can't be read -> moved to RejectedInboxMessage with MalformedPayload.| $BP_CREATOR (then CreateInstructionFromInboxHandler.RejectInboxMessageAsync)" \
  "outbox publisher| a rejection event.| $BP_PUBLISHER"
