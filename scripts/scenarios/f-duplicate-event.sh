#!/usr/bin/env bash
# Scenario F: the same event (same eventId) is published twice. Only one inbox row, one instruction.
#   scripts/scenarios/f-duplicate-event.sh
source "$(dirname "$0")/_scenario.sh"

title "F. Duplicate event"
mock_mode
ANNUITY="$(random_annuity)"
EVENT_ID="$(new_uuid)"
PAYLOAD="$(activation_json "$ANNUITY" "$EVENT_ID")"
publish "$ANNUITY" "$PAYLOAD"
publish "$ANNUITY" "$PAYLOAD"
echo "(the same message twice, eventId $EVENT_ID)"

steps \
  "activation consumer| the first copy is saved. The second hits the unique index on EventId, is recognised as a duplicate and only logged; its offset is still stored so Kafka moves on.| $BP_CONSUMER" \
  "instruction creator| ONE instruction is created.| $BP_CREATOR" \
  "instruction submitter| paid once.| $BP_SUBMITTER"
