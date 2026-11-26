#!/usr/bin/env bash
# Publishes an AnnuityActivated event to annuities.activated.v1 as the annuity-activation Kafka user.
#   scripts/publish-activation.sh                       ANN-100245, R18,500, a new eventId
#   scripts/publish-activation.sh ANN-100300 2500.50
#   scripts/publish-activation.sh ANN-100245 18500 <eventId>   re-publish the same event (duplicate demo)
source "$(dirname "$0")/_common.sh"

ANNUITY_ID="${1:-ANN-100245}"
AMOUNT="${2:-18500.00}"
EVENT_ID="${3:-$(new_uuid)}"
NOW="$(date -u +%Y-%m-%dT%H:%M:%SZ)"

PAYLOAD="{\"eventId\":\"$EVENT_ID\",\"eventType\":\"AnnuityActivated\",\"schemaVersion\":1,\"occurredAt\":\"$NOW\",\"annuityId\":\"$ANNUITY_ID\",\"clientId\":\"C-78456\",\"paymentAmount\":$AMOUNT,\"paymentFrequency\":\"MONTHLY\",\"paymentDay\":25,\"bankAccountId\":\"BA-4598\"}"

echo "$ANNUITY_ID|$PAYLOAD" | docker compose exec -T kafka /opt/kafka/bin/kafka-console-producer.sh \
  --bootstrap-server kafka:9092 --command-config /tmp/activation.properties \
  --topic annuities.activated.v1 --reader-property parse.key=true --reader-property "key.separator=|" 2>/dev/null

echo "Published AnnuityActivated for $ANNUITY_ID (eventId $EVENT_ID)"
echo "$PAYLOAD"
