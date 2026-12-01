#!/usr/bin/env bash
# Scenario J: schemaVersion 2, which this service does not understand. Rejected: UnsupportedSchemaVersion.
#   scripts/scenarios/j-unsupported-schema.sh
source "$(dirname "$0")/_scenario.sh"

title "J. Unsupported schema version"
ANNUITY="$(random_annuity)"
publish "$ANNUITY" "$(activation_json "$ANNUITY" "$(new_uuid)" 18500.00 2)"

steps \
  "activation consumer| saved to the inbox.| $BP_CONSUMER" \
  "instruction creator| schema version checked before validation -> RejectedInboxMessage, UnsupportedSchemaVersion.| $BP_CREATOR" \
  "outbox publisher| a rejection event.| $BP_PUBLISHER"
