namespace PaymentInstructions.Infrastructure.Persistence.Sql;

/// <summary>
/// Work-queue claims. UPDLOCK keeps the rows locked until the claiming transaction commits; READPAST makes
/// a second worker skip rows another worker holds instead of waiting, so two workers never get the same row.
/// The column lists are constants (EF needs every mapped column); every value is a parameter.
/// </summary>
/// <remarks>
/// The three table hints:
/// <list type="bullet">
/// <item><c>UPDLOCK</c>: take an update lock on each row read, held until the transaction ends, so nobody else can claim it.</item>
/// <item><c>READPAST</c>: skip rows someone else has locked instead of waiting for them, so workers never queue behind each other.</item>
/// <item><c>ROWLOCK</c>: lock single rows, not pages or the table, so other rows stay available.</item>
/// </list>
/// The status is written as a fixed number (<c>[StatusId] = 1</c>), not a parameter, on purpose: SQL Server only uses a
/// filtered index (<c>IX_PaymentInstruction_Due</c>, <c>IX_InboxMessage_Due</c>) if it can see when compiling the query
/// that the query falls inside the index's filter. Status numbers: 1 Pending, 2 Submitting, 3 Unknown (inbox: 1 Received).
/// </remarks>
internal static class InstructionSql
{
    /// <summary>Every mapped column of <c>dbo.PaymentInstruction</c>, so EF can build the entity from the raw SQL.</summary>
    private const string InstructionColumns =
        "[Id], [Reference], [SourceEventId], [AnnuityId], [ClientId], [Amount], [Currency], [Frequency], [PaymentDay], " +
        "[BankAccountId], [StatusId], [StatusVersion], [SubmissionAttempts], [ReconciliationAttempts], [NextAttemptAtUtc], " +
        "[LeaseExpiresAtUtc], [ExternalPaymentId], [LastErrorCode], [TraceParent], [CreatedAtUtc], [UpdatedAtUtc], [RowVersion]";

    /// <summary>Every mapped column of <c>dbo.InboxMessage</c>.</summary>
    private const string InboxColumns =
        "[Id], [EventId], [Topic], [Partition], [Offset], [Payload], [StatusId], " +
        "[LastErrorCode], [ProcessingAttempts], [NextAttemptAtUtc], [ReceivedAtUtc], [ProcessedAtUtc], [PaymentInstructionId], [TraceParent]";

    /// <summary>Submit job: Pending instructions that are due, soonest first.</summary>
    public const string LockDueForSubmission =
        "SELECT TOP (@batchSize) " + InstructionColumns + " " +
        "FROM [dbo].[PaymentInstruction] WITH (UPDLOCK, READPAST, ROWLOCK) " +
        "WHERE [StatusId] = 1 AND [NextAttemptAtUtc] <= @nowUtc " +
        "ORDER BY [NextAttemptAtUtc]";

    /// <summary>
    /// Reconcile job: Unknown instructions whose next check is due, plus Submitting ones whose lease has expired
    /// (the worker that claimed them died or hung), plus CancelRequested ones whose cancel call is due.
    /// </summary>
    public const string LockDueForReconciliation =
        "SELECT TOP (@batchSize) " + InstructionColumns + " " +
        "FROM [dbo].[PaymentInstruction] WITH (UPDLOCK, READPAST, ROWLOCK) " +
        "WHERE ([StatusId] = 3 AND [NextAttemptAtUtc] <= @nowUtc) " +
        "OR ([StatusId] = 2 AND [LeaseExpiresAtUtc] < @nowUtc) " +
        "OR ([StatusId] = 8 AND [NextAttemptAtUtc] <= @nowUtc) " +
        "ORDER BY [NextAttemptAtUtc]";

    /// <summary>Inbox job: Received messages that are due, oldest first (Id breaks ties, so the order is stable).</summary>
    public const string LockDueInbox =
        "SELECT TOP (@batchSize) " + InboxColumns + " " +
        "FROM [dbo].[InboxMessage] WITH (UPDLOCK, READPAST, ROWLOCK) " +
        "WHERE [StatusId] = 1 AND [NextAttemptAtUtc] <= @nowUtc " +
        "ORDER BY [NextAttemptAtUtc], [Id]";

    /// <summary>Takes the next number from the reference sequence. Unique across every copy of the service, without locks.</summary>
    public const string NextPaymentReference = "SELECT NEXT VALUE FOR [dbo].[PaymentReferenceSequence] AS [Value]";
}
