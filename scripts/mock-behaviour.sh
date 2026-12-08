#!/usr/bin/env bash
# Queues the next responses of the mock Payment Service.
#   scripts/mock-behaviour.sh process-then-timeout       the P-12345 case: paid, but the caller times out
#   scripts/mock-behaviour.sh slow                       times out and was NOT processed (resend is safe)
#   scripts/mock-behaviour.sh unavailable 10             503 ten times (retry limit, ManualReview)
#   scripts/mock-behaviour.sh reject                     business rejection (Failed, no retry)
#   scripts/mock-behaviour.sh status-unavailable         the next status check fails
#   scripts/mock-behaviour.sh cancel-unavailable         the next cancel gets 503 and changes nothing
#   scripts/mock-behaviour.sh cancel-refused             the next cancel is refused (CANCEL_NOT_ALLOWED), payment stays Succeeded
#   scripts/mock-behaviour.sh clear                      back to normal
#   scripts/mock-behaviour.sh payments                   what the mock has actually executed
source "$(dirname "$0")/_common.sh"

MODE="${1:?usage: mock-behaviour.sh <mode> [count] | clear | payments}"
case "$MODE" in
  clear) curl -s -X DELETE http://localhost:8090/admin/behaviour -o /dev/null -w "cleared (%{http_code})\n" ;;
  payments) curl -s http://localhost:8090/admin/payments; echo ;;
  *) curl -s -X POST http://localhost:8090/admin/behaviour -H 'Content-Type: application/json' \
       -d "{\"mode\":\"$MODE\",\"count\":${2:-1}}" -o /dev/null -w "queued $MODE x${2:-1} (%{http_code})\n" ;;
esac
