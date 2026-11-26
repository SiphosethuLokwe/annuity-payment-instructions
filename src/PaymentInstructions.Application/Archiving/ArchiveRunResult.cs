namespace PaymentInstructions.Application.Archiving;

public sealed record ArchiveRunResult
{
    public required int InboxRows { get; init; }

    public required int OutboxRows { get; init; }
}
