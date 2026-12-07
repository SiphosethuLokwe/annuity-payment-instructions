#!/usr/bin/env bash
# Cancels an instruction so it can be corrected, as the operations console would, through the gateway.
#   scripts/cancel.sh P-12345 "Amount corrected by the annuity team"
# Pending and ManualReview are cancelled at once (200). Succeeded returns 202 CancelRequested: the reconciler asks the
# Payment Service to cancel, and the annuity stays held until it confirms. Submitting and Unknown get 409 (wait).
# Then publish the corrected activation with a new eventId: it creates a new instruction with a new reference
# (if it arrives while CancelRequested, it waits in the inbox until the cancel is confirmed).
# Uses the operations-console client, the only one with scope payment-instructions.review.
source "$(dirname "$0")/_common.sh"

REFERENCE="${1:?usage: scripts/cancel.sh <P-reference> \"<reason>\"}"
REASON="${2:?reason required}"

if [[ ! "$REFERENCE" =~ ^P-[0-9]+$ ]]; then
  echo "Reference must look like P-12345" >&2
  exit 1
fi

ID="$(sql "SELECT [Id] FROM [dbo].[PaymentInstruction] WHERE [Reference] = '$REFERENCE'" | tail -1 | tr -d '\r ')"
if [[ ! "$ID" =~ ^[0-9A-Fa-f-]{36}$ ]]; then
  echo "No instruction $REFERENCE" >&2
  exit 1
fi

TOKEN="$(curl -s -X POST http://localhost:8180/realms/annuities/protocol/openid-connect/token \
  -d grant_type=client_credentials \
  -d client_id=operations-console \
  -d "client_secret=$OPERATIONS_CONSOLE_CLIENT_SECRET" \
  | sed -E 's/.*"access_token":"([^"]+)".*/\1/')"

BODY="$(python -c 'import json,sys; print(json.dumps({"reason":sys.argv[1]}))' "$REASON" 2>/dev/null \
  || python3 -c 'import json,sys; print(json.dumps({"reason":sys.argv[1]}))' "$REASON")"

curl -s -i -X POST "http://localhost:8080/api/v1/payment-instructions/$ID/cancel" \
  -H "Authorization: Bearer $TOKEN" \
  -H "Content-Type: application/json" \
  -d "$BODY"
echo
