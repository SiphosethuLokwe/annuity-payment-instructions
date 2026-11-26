#!/usr/bin/env bash
# Push: reads the status topic as the payment-status-reader Kafka user, from the beginning.
source "$(dirname "$0")/_common.sh"

docker compose exec -T kafka /opt/kafka/bin/kafka-console-consumer.sh \
  --bootstrap-server kafka:9092 --command-config /tmp/status-reader.properties \
  --group payment-status-reader --topic annuities.payment-instruction-status.v1 \
  --from-beginning --formatter-property print.key=true --timeout-ms "${1:-5000}" 2>/dev/null || true
