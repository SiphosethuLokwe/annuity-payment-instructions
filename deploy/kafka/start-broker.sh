#!/bin/sh
# Single-node KRaft broker with SASL/PLAIN and ACLs. Passwords come from the environment (compose reads .env);
# nothing secret is baked into the image or committed.
set -eu

PROPS=/tmp/server.properties
JAAS="org.apache.kafka.common.security.plain.PlainLoginModule required username=\"admin\" password=\"${KAFKA_ADMIN_PASSWORD}\" user_admin=\"${KAFKA_ADMIN_PASSWORD}\" user_payment-instruction-service=\"${KAFKA_SERVICE_PASSWORD}\" user_annuity-activation=\"${KAFKA_ACTIVATION_PASSWORD}\" user_payment-status-reader=\"${KAFKA_STATUS_READER_PASSWORD}\";"

cat > "$PROPS" <<EOF
process.roles=broker,controller
node.id=1
controller.quorum.voters=1@kafka:9093
controller.listener.names=CONTROLLER
listeners=INTERNAL://:9092,CONTROLLER://:9093,EXTERNAL://:29092
advertised.listeners=INTERNAL://kafka:9092,EXTERNAL://localhost:29092
listener.security.protocol.map=INTERNAL:SASL_PLAINTEXT,EXTERNAL:SASL_PLAINTEXT,CONTROLLER:PLAINTEXT
inter.broker.listener.name=INTERNAL
sasl.enabled.mechanisms=PLAIN
sasl.mechanism.inter.broker.protocol=PLAIN
listener.name.internal.plain.sasl.jaas.config=${JAAS}
listener.name.external.plain.sasl.jaas.config=${JAAS}
authorizer.class.name=org.apache.kafka.metadata.authorizer.StandardAuthorizer
# admin runs topic and ACL set-up; ANONYMOUS is the broker talking to its own controller on the
# CONTROLLER listener, which is not advertised or published.
super.users=User:admin;User:ANONYMOUS
allow.everyone.if.no.acl.found=false
auto.create.topics.enable=false
num.partitions=3
offsets.topic.replication.factor=1
transaction.state.log.replication.factor=1
transaction.state.log.min.isr=1
group.initial.rebalance.delay.ms=0
log.dirs=/home/kafka/data
EOF

cat > /tmp/admin.properties <<EOF
security.protocol=SASL_PLAINTEXT
sasl.mechanism=PLAIN
sasl.jaas.config=org.apache.kafka.common.security.plain.PlainLoginModule required username="admin" password="${KAFKA_ADMIN_PASSWORD}";
EOF

cat > /tmp/activation.properties <<EOF
security.protocol=SASL_PLAINTEXT
sasl.mechanism=PLAIN
sasl.jaas.config=org.apache.kafka.common.security.plain.PlainLoginModule required username="annuity-activation" password="${KAFKA_ACTIVATION_PASSWORD}";
EOF

cat > /tmp/status-reader.properties <<EOF
security.protocol=SASL_PLAINTEXT
sasl.mechanism=PLAIN
sasl.jaas.config=org.apache.kafka.common.security.plain.PlainLoginModule required username="payment-status-reader" password="${KAFKA_STATUS_READER_PASSWORD}";
EOF

/opt/kafka/bin/kafka-storage.sh format --ignore-formatted --cluster-id "${KAFKA_CLUSTER_ID}" --config "$PROPS"
exec /opt/kafka/bin/kafka-server-start.sh "$PROPS"
