namespace PaymentInstructions.Infrastructure.Persistence.Sql;

/// <summary>
/// Work-queue claims. UPDLOCK keeps the rows locked until the claiming transaction commits; READPAST makes
/// a second worker skip rows another worker holds instead of waiting, so two workers never get the same row.
/// The column lists are constants (EF needs every mapped column); every value is a parameter.
/// </summary>
internal static class InstructionSql
{
    private const string InstructionColumns =
        "[Id], [Reference], [SourceEventId], [AnnuityId], [ClientId], [Amount], [Currency], [Frequency], [PaymentDay], " +
        "[BankAccountId], [StatusId], [StatusVersion], [SubmissionAttempts], [ReconciliationAttempts], [NextAttemptAtUtc], " +
        "[LeaseExpiresAtUtc], [ExternalPaymentId], [LastErrorCode], [CreatedAtUtc], [UpdatedAtUtc], [RowVersion]";

    private const string InboxColumns =
        "[Id], [EventId], [Topic], [Partition], [Offset], [Payload], [StatusId], [RejectionReasonCode], [RejectionDetail], " +
        "[LastErrorCode], [ProcessingAttempts], [NextAttemptAtUtc], [ReceivedAtUtc], [ProcessedAtUtc], [PaymentInstructionId]";

    public const string LockDueForSubmission =
        "SELECT TOP (@batchSize) " + InstructionColumns + " " +
        "FROM [dbo].[PaymentInstruction] WITH (UPDLOCK, READPAST, ROWLOCK) " +
        "WHERE [StatusId] = 1 AND [NextAttemptAtUtc] <= @nowUtc " +
        "ORDER BY [NextAttemptAtUtc]";

    public const string LockDueForReconciliation =
        "SELECT TOP (@batchSize) " + InstructionColumns + " " +
        "FROM [dbo].[PaymentInstruction] WITH (UPDLOCK, READPAST, ROWLOCK) " +
        "WHERE ([StatusId] = 3 AND [NextAttemptAtUtc] <= @nowUtc) " +
        "OR ([StatusId] = 2 AND [LeaseExpiresAtUtc] < @nowUtc) " +
        "ORDER BY [NextAttemptAtUtc]";

    public const string LockDueInbox =
        "SELECT TOP (@batchSize) " + InboxColumns + " " +
        "FROM [dbo].[InboxMessage] WITH (UPDLOCK, READPAST, ROWLOCK) " +
        "WHERE [StatusId] = 1 AND [NextAttemptAtUtc] <= @nowUtc " +
        "ORDER BY [NextAttemptAtUtc], [Id]";

    public const string NextPaymentReference = "SELECT NEXT VALUE FOR [dbo].[PaymentReferenceSequence] AS [Value]";
}
