#!/usr/bin/env bash
# Resolves an instruction in ManualReview, as the operations console would, through the gateway.
#   scripts/review.sh P-12345 Resend        "Provider confirmed it never received it"
#   scripts/review.sh P-12345 MarkSucceeded "On the provider's settlement report" PAY-889
#   scripts/review.sh P-12345 Cancel        "Annuity closed; claims team to handle"
# Uses the operations-console client, the only one with scope payment-instructions.review.
source "$(dirname "$0")/_common.sh"

REFERENCE="${1:?usage: scripts/review.sh <P-reference> <Resend|MarkSucceeded|Cancel> \"<reason>\" [paymentId]}"
DECISION="${2:?decision required: Resend, MarkSucceeded or Cancel}"
REASON="${3:?reason required}"
PAYMENT_ID="${4:-}"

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

BODY="$(python -c 'import json,sys; d={"decision":sys.argv[1],"reason":sys.argv[2]}; d.update({"externalPaymentId":sys.argv[3]} if sys.argv[3] else {}); print(json.dumps(d))' \
  "$DECISION" "$REASON" "$PAYMENT_ID" 2>/dev/null \
  || python3 -c 'import json,sys; d={"decision":sys.argv[1],"reason":sys.argv[2]}; d.update({"externalPaymentId":sys.argv[3]} if sys.argv[3] else {}); print(json.dumps(d))' \
  "$DECISION" "$REASON" "$PAYMENT_ID")"

curl -s -i -X POST "http://localhost:8080/api/v1/payment-instructions/$ID/review" \
  -H "Authorization: Bearer $TOKEN" \
  -H "Content-Type: application/json" \
  -d "$BODY"
echo
