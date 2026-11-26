#!/usr/bin/env bash
# Client-credentials token for the payment-status-reader application (scope payment-instructions.read).
#   TOKEN=$(scripts/get-token.sh)
source "$(dirname "$0")/_common.sh"

curl -s -X POST http://localhost:8180/realms/annuities/protocol/openid-connect/token \
  -d grant_type=client_credentials \
  -d client_id=payment-status-reader \
  -d "client_secret=$PAYMENT_STATUS_READER_CLIENT_SECRET" \
  | sed -E 's/.*"access_token":"([^"]+)".*/\1/'
