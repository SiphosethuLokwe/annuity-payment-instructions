#!/bin/sh
# Dev-mode Vault: writes each application's secrets at a known path, a policy that can read only that
# path, and a token per application bound to its policy. Applications never get the root token.
set -eu

export VAULT_ADDR=http://vault:8200
export VAULT_TOKEN="$VAULT_DEV_ROOT_TOKEN"

until vault status >/dev/null 2>&1; do echo "waiting for vault..."; sleep 1; done

SQL_SERVER="Server=mssql,1433;Database=PaymentInstructions;TrustServerCertificate=true;Encrypt=true"
# The same database reached from the host (Visual Studio debugging) through the published port.
SQL_SERVER_LOCAL="Server=localhost,14333;Database=PaymentInstructions;TrustServerCertificate=true;Encrypt=true"

vault kv put secret/payment-instruction-service \
  client_secret="$PAYMENT_INSTRUCTION_SERVICE_CLIENT_SECRET" \
  kafka_password="$KAFKA_SERVICE_PASSWORD" \
  sql_connection_string="$SQL_SERVER;User Id=payment_instruction_app;Password=$SQL_APP_PASSWORD" \
  sql_connection_string_local="$SQL_SERVER_LOCAL;User Id=payment_instruction_app;Password=$SQL_APP_PASSWORD"

vault kv put secret/db-migrations \
  sql_connection_string="$SQL_SERVER;User Id=sa;Password=$MSSQL_SA_PASSWORD" \
  sql_connection_string_local="$SQL_SERVER_LOCAL;User Id=sa;Password=$MSSQL_SA_PASSWORD" \
  app_login_password="$SQL_APP_PASSWORD"

vault kv put secret/payment-status-reader \
  client_secret="$PAYMENT_STATUS_READER_CLIENT_SECRET" \
  kafka_password="$KAFKA_STATUS_READER_PASSWORD"

vault kv put secret/annuity-activation kafka_password="$KAFKA_ACTIVATION_PASSWORD"

policy() {
  printf 'path "secret/data/%s" { capabilities = ["read"] }\n' "$1" | vault policy write "$1" -
}
policy payment-instruction-service
policy db-migrations

# Fixed token ids from .env, so compose can hand each app its own least-privilege token.
vault token revoke "$VAULT_SERVICE_TOKEN" >/dev/null 2>&1 || true
vault token revoke "$VAULT_MIGRATOR_TOKEN" >/dev/null 2>&1 || true
vault token create -id="$VAULT_SERVICE_TOKEN" -policy=payment-instruction-service -orphan -period=24h >/dev/null
vault token create -id="$VAULT_MIGRATOR_TOKEN" -policy=db-migrations -orphan -period=24h >/dev/null

echo "Vault seeded: secret/payment-instruction-service, secret/db-migrations, secret/payment-status-reader, secret/annuity-activation"
