namespace PaymentInstructions.Domain.Entities;

/// <summary>
/// Append-only: one row per inconclusive status check, written in the same transaction as the instruction's
/// new attempt count. Status changes live in <see cref="PaymentInstructionAudit"/>; these rows show what
/// happened while the status stood still.
/// </summary>
public sealed class PaymentInstructionStatusCheck
{
    public long Id { get; init; }

    public required Guid PaymentInstructionId { get; init; }

    public required int Attempt { get; init; }

    public required string OutcomeCode { get; init; }

    public required string Actor { get; init; }

    public required string? TraceId { get; init; }

    public required DateTime CheckedAtUtc { get; init; }
}
