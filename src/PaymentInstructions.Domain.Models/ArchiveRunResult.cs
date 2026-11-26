namespace PaymentInstructions.Domain.Models;

public sealed record ArchiveRunResult
{
    public required int InboxRows { get; init; }

    public required int RejectedRows { get; init; }

    public required int OutboxRows { get; init; }
}
