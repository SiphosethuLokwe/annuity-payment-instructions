namespace PaymentInstructions.Infrastructure.Persistence.Sql;

/// <summary>
/// One statement per batch: DELETE ... OUTPUT DELETED.* INTO the archive table, so a row is moved
/// exactly once or not at all. Only finished rows qualify. Batches stay below 5,000 rows so SQL Server
/// keeps row locks and the workers keep running.
/// </summary>
internal static class ArchiveSql
{
    /// <summary>Processed (StatusId 2) inbox rows older than the cut-off.</summary>
    public const string ArchiveInboxBatch =
        "DELETE TOP (@batchSize) FROM [dbo].[InboxMessage] " +
        "OUTPUT DELETED.[Id], DELETED.[EventId], DELETED.[Topic], DELETED.[Partition], DELETED.[Offset], DELETED.[Payload], " +
        "DELETED.[StatusId], DELETED.[LastErrorCode], " +
        "DELETED.[ProcessingAttempts], DELETED.[ReceivedAtUtc], DELETED.[ProcessedAtUtc], DELETED.[PaymentInstructionId], DELETED.[TraceParent] " +
        "INTO [archive].[InboxMessage] ([Id], [EventId], [Topic], [Partition], [Offset], [Payload], [StatusId], " +
        "[LastErrorCode], [ProcessingAttempts], [ReceivedAtUtc], [ProcessedAtUtc], [PaymentInstructionId], [TraceParent]) " +
        "WHERE [StatusId] = 2 AND [ProcessedAtUtc] < @olderThanUtc";

    /// <summary>Rejected messages older than the cut-off.</summary>
    public const string ArchiveRejectedBatch =
        "DELETE TOP (@batchSize) FROM [dbo].[RejectedInboxMessage] " +
        "OUTPUT DELETED.[Id], DELETED.[EventId], DELETED.[Topic], DELETED.[Partition], DELETED.[Offset], DELETED.[Payload], " +
        "DELETED.[AnnuityId], DELETED.[RejectionReasonCode], DELETED.[RejectionDetail], DELETED.[ProcessingAttempts], " +
        "DELETED.[ReceivedAtUtc], DELETED.[RejectedAtUtc] " +
        "INTO [archive].[RejectedInboxMessage] ([Id], [EventId], [Topic], [Partition], [Offset], [Payload], [AnnuityId], " +
        "[RejectionReasonCode], [RejectionDetail], [ProcessingAttempts], [ReceivedAtUtc], [RejectedAtUtc]) " +
        "WHERE [RejectedAtUtc] < @olderThanUtc";

    /// <summary>Published outbox events older than the cut-off. Unsent events (PublishedAtUtc NULL) never qualify.</summary>
    public const string ArchiveOutboxBatch =
        "DELETE TOP (@batchSize) FROM [dbo].[OutboxMessage] " +
        "OUTPUT DELETED.[Id], DELETED.[EventId], DELETED.[Topic], DELETED.[MessageKey], DELETED.[EventType], DELETED.[Payload], " +
        "DELETED.[CreatedAtUtc], DELETED.[PublishedAtUtc], DELETED.[PublishAttempts], DELETED.[TraceParent] " +
        "INTO [archive].[OutboxMessage] ([Id], [EventId], [Topic], [MessageKey], [EventType], [Payload], [CreatedAtUtc], [PublishedAtUtc], [PublishAttempts], [TraceParent]) " +
        "WHERE [PublishedAtUtc] IS NOT NULL AND [PublishedAtUtc] < @olderThanUtc";
}
