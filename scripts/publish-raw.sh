#!/usr/bin/env bash
# Publishes any text as an activation, to show that a malformed message is kept and rejected, not lost.
#   scripts/publish-raw.sh '{not json'
source "$(dirname "$0")/_common.sh"

echo "${1:?usage: publish-raw.sh '<text>'}" | docker compose exec -T kafka /opt/kafka/bin/kafka-console-producer.sh \
  --bootstrap-server kafka:9092 --command-config /tmp/activation.properties --topic annuities.activated.v1 2>/dev/null
echo "Published raw message"
