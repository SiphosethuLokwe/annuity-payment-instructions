#!/bin/sh
# Creates the topics explicitly (auto-create is off, like production) and the ACLs that give each
# application only what it needs.
set -eu

BIN=/opt/kafka/bin
BOOTSTRAP=kafka:9092
CONFIG=/tmp/admin.properties

cat > "$CONFIG" <<EOF
security.protocol=SASL_PLAINTEXT
sasl.mechanism=PLAIN
sasl.jaas.config=org.apache.kafka.common.security.plain.PlainLoginModule required username="admin" password="${KAFKA_ADMIN_PASSWORD}";
EOF

until $BIN/kafka-topics.sh --bootstrap-server $BOOTSTRAP --command-config $CONFIG --list >/dev/null 2>&1; do
  echo "waiting for kafka..."; sleep 2
done

SEVEN_DAYS_MS=604800000

$BIN/kafka-topics.sh --bootstrap-server $BOOTSTRAP --command-config $CONFIG --create --if-not-exists \
  --topic annuities.activated.v1 --partitions 3 --replication-factor 1 --config retention.ms=$SEVEN_DAYS_MS

# Compacted: Kafka keeps at least the latest status per instruction (key = instruction id).
$BIN/kafka-topics.sh --bootstrap-server $BOOTSTRAP --command-config $CONFIG --create --if-not-exists \
  --topic annuities.payment-instruction-status.v1 --partitions 3 --replication-factor 1 \
  --config cleanup.policy=compact --config min.compaction.lag.ms=60000

$BIN/kafka-topics.sh --bootstrap-server $BOOTSTRAP --command-config $CONFIG --create --if-not-exists \
  --topic annuities.payment-instruction-rejections.v1 --partitions 3 --replication-factor 1 --config retention.ms=$SEVEN_DAYS_MS

acl() { $BIN/kafka-acls.sh --bootstrap-server $BOOTSTRAP --command-config $CONFIG --add --force "$@" >/dev/null; }

# The activation system may only publish activations and read rejections.
acl --allow-principal User:annuity-activation --operation Write --operation Describe --topic annuities.activated.v1
acl --allow-principal User:annuity-activation --operation Read --operation Describe --topic annuities.payment-instruction-rejections.v1
acl --allow-principal User:annuity-activation --operation Read --group annuity-activation

# This service reads activations (its own group) and writes statuses and rejections.
acl --allow-principal User:payment-instruction-service --operation Read --operation Describe --topic annuities.activated.v1
acl --allow-principal User:payment-instruction-service --operation Read --group payment-instruction-service
acl --allow-principal User:payment-instruction-service --operation Write --operation Describe --topic annuities.payment-instruction-status.v1
acl --allow-principal User:payment-instruction-service --operation Write --operation Describe --topic annuities.payment-instruction-rejections.v1
acl --allow-principal User:payment-instruction-service --operation IdempotentWrite --cluster

# A consuming system may only read the status topic, in its own group.
acl --allow-principal User:payment-status-reader --operation Read --operation Describe --topic annuities.payment-instruction-status.v1
acl --allow-principal User:payment-status-reader --operation Read --group payment-status-reader

echo "Topics:"; $BIN/kafka-topics.sh --bootstrap-server $BOOTSTRAP --command-config $CONFIG --list
echo "ACLs:"; $BIN/kafka-acls.sh --bootstrap-server $BOOTSTRAP --command-config $CONFIG --list
