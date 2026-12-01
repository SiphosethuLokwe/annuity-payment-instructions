namespace PaymentInstructions.Domain.Models;

/// <summary>How many rows one archive run moved from each live table to the archive schema.</summary>
/// <remarks>Returned by <c>ArchiveFinishedMessagesHandler</c> to <c>ArchiveWorker</c>.</remarks>
public sealed record ArchiveRunResult
{
    public required int InboxRows { get; init; }

    public required int RejectedRows { get; init; }

    public required int OutboxRows { get; init; }
}
