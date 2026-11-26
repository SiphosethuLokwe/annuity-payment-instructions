#!/usr/bin/env bash
# Shared helpers. Works in Git Bash on Windows (stops it rewriting container paths) and on Linux/macOS.
set -euo pipefail
export MSYS_NO_PATHCONV=1

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

if [[ ! -f .env ]]; then
  echo "Missing .env: run  cp .env.example .env" >&2
  exit 1
fi
# shellcheck disable=SC1091
set -a; source .env; set +a

new_uuid() {
  if command -v uuidgen >/dev/null 2>&1; then uuidgen | tr 'A-Z' 'a-z'
  else python -c "import uuid; print(uuid.uuid4())" 2>/dev/null || python3 -c "import uuid; print(uuid.uuid4())"
  fi
}

sql() {
  docker compose exec -T mssql /opt/mssql-tools18/bin/sqlcmd -b -C -S localhost -U sa -P "$MSSQL_SA_PASSWORD" \
    -d PaymentInstructions -W -s ' | ' -Q "SET NOCOUNT ON; $1"
}
