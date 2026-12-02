namespace PaymentInstructions.Domain.Models.Queries;

/// <summary>One line of an instruction's history, as returned by <c>GET /api/v1/payment-instructions/{id}/history</c>.</summary>
/// <remarks>
/// A read-only copy of a <c>PaymentInstructionAudit</c> row, built by <c>PaymentInstructionReadStore.GetHistoryAsync</c>,
/// with the statuses as text.
/// </remarks>
public sealed record StatusHistoryEntry
{
    /// <summary>Null on the first entry, when the instruction was created.</summary>
    public required string? FromStatus { get; init; }

    public required string ToStatus { get; init; }

    public required int StatusVersion { get; init; }

    public required string Reason { get; init; }

    public required string Actor { get; init; }

    public required string? TraceId { get; init; }

    public required DateTime OccurredAtUtc { get; init; }
}
