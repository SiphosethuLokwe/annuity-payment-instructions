#!/usr/bin/env bash
# Empties the local database so a demo or test scenario starts from nothing:
#   working tables, the archive schema, identity counters, the payment reference sequence (back to P-12345),
#   and the mock Payment Service's executed payments and queued behaviour.
# Keeps the schema, the status lookup tables and the migration history.
#   scripts/reset-data.sh        asks first
#   scripts/reset-data.sh -y     no question
# Kafka messages already consumed are not replayed: the consumer group's committed offsets are left alone.
source "$(dirname "$0")/_common.sh"

if [[ "${1:-}" != "-y" ]]; then
  read -r -p "Delete every instruction, inbox, rejected, outbox, audit and archive row in the local database? [y/N] " answer
  [[ "$answer" =~ ^[Yy]$ ]] || { echo "Nothing deleted."; exit 0; }
fi

# One transaction: children before parents (audit and status checks before instruction), all or nothing.
# QUOTED_IDENTIFIER must be ON to delete from tables with filtered indexes; sqlcmd -Q starts with it OFF.
sql "SET QUOTED_IDENTIFIER ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
  DELETE FROM [dbo].[PaymentInstructionAudit];
  DELETE FROM [dbo].[PaymentInstructionStatusCheck];
  DELETE FROM [dbo].[PaymentInstruction];
  DELETE FROM [dbo].[InboxMessage];
  DELETE FROM [dbo].[RejectedInboxMessage];
  DELETE FROM [dbo].[OutboxMessage];
  DELETE FROM [archive].[InboxMessage];
  DELETE FROM [archive].[RejectedInboxMessage];
  DELETE FROM [archive].[OutboxMessage];
  DBCC CHECKIDENT ('[dbo].[PaymentInstructionAudit]', RESEED, 0) WITH NO_INFOMSGS;
  DBCC CHECKIDENT ('[dbo].[PaymentInstructionStatusCheck]', RESEED, 0) WITH NO_INFOMSGS;
  DBCC CHECKIDENT ('[dbo].[InboxMessage]', RESEED, 0) WITH NO_INFOMSGS;
  DBCC CHECKIDENT ('[dbo].[OutboxMessage]', RESEED, 0) WITH NO_INFOMSGS;
  ALTER SEQUENCE [dbo].[PaymentReferenceSequence] RESTART;
COMMIT;"

# The mock remembers payments by reference; with the sequence restarted, a remembered P-12345 would look like a reused key.
# Judged by the HTTP status: -o /dev/null fails in Git Bash once path conversion is off. Both answers have no body.
clear_mock() {
  local code
  code=$(curl -s -X DELETE "http://localhost:8090/admin/$1" -w "%{http_code}" || true)
  if [[ "$code" == 2* ]]; then echo "mock $1 cleared ($code)"
  else echo "mock Payment Service did not clear $1 (HTTP ${code:-no answer}); is it running on :8090?" >&2
  fi
}
clear_mock payments
clear_mock behaviour

sql "SELECT 'PaymentInstruction' AS [Table], COUNT(*) AS [Rows] FROM [dbo].[PaymentInstruction]
UNION ALL SELECT 'PaymentInstructionAudit', COUNT(*) FROM [dbo].[PaymentInstructionAudit]
UNION ALL SELECT 'PaymentInstructionStatusCheck', COUNT(*) FROM [dbo].[PaymentInstructionStatusCheck]
UNION ALL SELECT 'InboxMessage', COUNT(*) FROM [dbo].[InboxMessage]
UNION ALL SELECT 'RejectedInboxMessage', COUNT(*) FROM [dbo].[RejectedInboxMessage]
UNION ALL SELECT 'OutboxMessage', COUNT(*) FROM [dbo].[OutboxMessage]
UNION ALL SELECT 'archive (all)', (SELECT COUNT(*) FROM [archive].[InboxMessage]) + (SELECT COUNT(*) FROM [archive].[RejectedInboxMessage]) + (SELECT COUNT(*) FROM [archive].[OutboxMessage]);"
echo "Done. The next instruction will be P-12345."
