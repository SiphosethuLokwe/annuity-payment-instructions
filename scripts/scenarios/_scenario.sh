#!/usr/bin/env bash
# Shared helpers for the scenario scripts. Each scenario:
#   1. puts the mock Payment Service in the right mode,
#   2. publishes its message(s) to annuities.activated.v1,
#   3. prints which Visual Studio "Debug: <job> only" profile to run next, in order, and what you should see.
# Every run uses a new eventId and (where it can) a new annuity id, so a scenario can be run again without a reset.
# shellcheck disable=SC1091
source "$(dirname "${BASH_SOURCE[0]}")/../_common.sh"

MOCK_ADMIN="http://localhost:8090/admin"

# A fresh eligible annuity id (the eligibility stub accepts any ANN-<digits> except its three special ones).
random_annuity() {
  printf 'ANN-6%05d' "$(( (RANDOM * 32768 + RANDOM) % 100000 ))"
}

# An AnnuityActivated payload. Usage: activation_json <annuityId> [eventId] [amount] [schemaVersion]
activation_json() {
  local annuity="$1" event_id="${2:-$(new_uuid)}" amount="${3:-18500.00}" schema="${4:-1}"
  local now; now="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  printf '{"eventId":"%s","eventType":"AnnuityActivated","schemaVersion":%s,"occurredAt":"%s","annuityId":"%s","clientId":"C-78456","paymentAmount":%s,"paymentFrequency":"MONTHLY","paymentDay":25,"bankAccountId":"BA-4598"}' \
    "$event_id" "$schema" "$now" "$annuity" "$amount"
}

# Publishes one message with a key, as the annuity-activation Kafka user. Usage: publish <key> <value>
publish() {
  local key="$1" value="$2"
  echo "$key|$value" | docker compose exec -T kafka /opt/kafka/bin/kafka-console-producer.sh \
    --bootstrap-server kafka:9092 --command-config /tmp/activation.properties \
    --topic annuities.activated.v1 --reader-property parse.key=true --reader-property "key.separator=|" 2>/dev/null
  echo "Published  key=$key"
  echo "           $value"
}

# Empties the mock's behaviour queue, then queues <mode> <count> times (no mode: leave it normal).
# The answers are captured rather than sent to -o /dev/null, which fails in Git Bash once path conversion is off.
mock_mode() {
  local code
  code=$(curl -s -X DELETE "$MOCK_ADMIN/behaviour" -w "%{http_code}" || true)
  [[ "$code" == 2* ]] || { echo "Mock Payment Service not answering on :8090 (HTTP ${code:-none})" >&2; exit 1; }
  if [[ -n "${1:-}" ]]; then
    code=$(curl -s -X POST "$MOCK_ADMIN/behaviour" -H 'Content-Type: application/json' \
      -d "{\"mode\":\"$1\",\"count\":${2:-1}}" -w "%{http_code}" || true)
    [[ "$code" == 2* ]] || { echo "Mock refused mode $1 (HTTP ${code:-none})" >&2; exit 1; }
    echo "Mock       next ${2:-1} payment call(s): $1"
  else
    echo "Mock       normal (every payment succeeds)"
  fi
}

title() {
  echo
  echo "=== $1"
  echo
}

# Prints the walk-through. Each argument is one step: "Profile | what happens | where to break".
steps() {
  echo
  echo "Now in Visual Studio, run these profiles one at a time (stop each before starting the next):"
  local n=1
  for step in "$@"; do
    IFS='|' read -r profile happens breakpoint <<<"$step"
    echo
    echo "  $n. Debug: ${profile} only"
    echo "     What happens:${happens}"
    [[ -n "${breakpoint// }" ]] && echo "     Break in:    ${breakpoint# }"
    n=$((n + 1))
  done
  echo
  echo "Check the result any time:  scripts/show-data.sh"
  echo "What the mock really paid:  scripts/mock-behaviour.sh payments"
}

# Breakpoint locations, so every scenario names them the same way.
BP_CONSUMER="ActivationConsumerWorker.SaveToInboxThenStoreOffsetAsync -> AnnuityActivatedHandler.SaveToInboxAsync"
BP_CREATOR="CreateInstructionFromInboxHandler.ValidateAndCreateInstructionAsync"
BP_SUBMITTER="SubmitDueInstructionsHandler.SendToPaymentServiceAsync -> PaymentServiceClient.SubmitAsync"
BP_RECONCILER="ReconcileInstructionsHandler.CheckStatusWithPaymentServiceAsync -> PaymentServiceClient.GetStatusAsync"
BP_PUBLISHER="PublishOutboxHandler.PublishUnsentEventsAsync"
