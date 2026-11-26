#!/usr/bin/env bash
# Pull: asks the status API through the gateway, with a token.
#   scripts/status.sh ANN-100245
#   scripts/status.sh ANN-100245 --no-token     shows the gateway refusing the call (401)
source "$(dirname "$0")/_common.sh"

ANNUITY_ID="${1:-ANN-100245}"
if [[ "${2:-}" == "--no-token" ]]; then
  curl -s -i "http://localhost:8080/api/v1/payment-instructions?annuityId=$ANNUITY_ID" | head -1
  exit 0
fi

TOKEN="$("$(dirname "$0")/get-token.sh")"
curl -s -H "Authorization: Bearer $TOKEN" "http://localhost:8080/api/v1/payment-instructions?annuityId=$ANNUITY_ID"
echo
