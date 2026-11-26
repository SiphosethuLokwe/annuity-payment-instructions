using PaymentInstructions.Domain.PaymentInstructions;

namespace PaymentInstructions.Infrastructure.Persistence.Entities;

/// <summary>Append-only: one row per status change, written in the same transaction as the change.</summary>
internal sealed class PaymentInstructionAudit
{
    public long Id { get; init; }

    public required Guid PaymentInstructionId { get; init; }

    public required PaymentInstructionStatus? FromStatus { get; init; }

    public required PaymentInstructionStatus ToStatus { get; init; }

    public required int StatusVersion { get; init; }

    public required string Reason { get; init; }

    public required string Actor { get; init; }

    public required string? TraceId { get; init; }

    public required DateTime OccurredAtUtc { get; init; }
}
