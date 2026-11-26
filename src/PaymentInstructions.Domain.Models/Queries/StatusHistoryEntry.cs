namespace PaymentInstructions.Domain.Models.Queries;

public sealed record StatusHistoryEntry
{
    public required string? FromStatus { get; init; }

    public required string ToStatus { get; init; }

    public required int StatusVersion { get; init; }

    public required string Reason { get; init; }

    public required string Actor { get; init; }

    public required string? TraceId { get; init; }

    public required DateTime OccurredAtUtc { get; init; }
}
