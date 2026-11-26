#!/usr/bin/env bash
# What SSMS would show: instructions, their audit trail, the inbox, rejected messages and the outbox.
source "$(dirname "$0")/_common.sh"

echo "== Payment instructions"
sql "SELECT Reference, Status, StatusVersion, AnnuityId, SubmissionAttempts, ReconciliationAttempts, LastErrorCode, ExternalPaymentId FROM vw_PaymentInstruction ORDER BY CreatedAtUtc;"
echo; echo "== Audit trail"
sql "SELECT Reference, StatusVersion, FromStatus, ToStatus, Actor, Reason FROM vw_PaymentInstructionAudit ORDER BY Reference, StatusVersion;"
echo; echo "== Inbox"
sql "SELECT Id, EventId, Status, RejectionReasonCode, ProcessingAttempts, [Partition], [Offset] FROM vw_InboxMessage ORDER BY Id;"
echo; echo "== Rejected (moved out of the inbox)"
sql "SELECT Id, EventId, AnnuityId, Reason, LEFT(Detail, 60) AS Detail, [Partition], [Offset] FROM vw_RejectedInboxMessage ORDER BY Id;"
echo; echo "== Outbox"
sql "SELECT Id, EventType, Topic, MessageKey, CASE WHEN PublishedAtUtc IS NULL THEN 'waiting' ELSE 'published' END AS State FROM OutboxMessage ORDER BY Id;"
