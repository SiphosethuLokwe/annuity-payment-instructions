using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities;

/// <summary>
/// One status change of a payment instruction, recorded in memory by <c>PaymentInstruction.MoveTo</c>.
/// </summary>
/// <remarks>
/// Held in <c>RecordedTransitions</c> until the next save. <c>PaymentInstructionsDbContext.SaveChangesAsync</c> then
/// turns each one into a <see cref="PaymentInstructionAudit"/> row and an <see cref="OutboxMessage"/> in the same
/// transaction as the change. This is how the entity says "this happened" without knowing about the database.
/// </remarks>
public sealed record StatusTransition
{
    /// <summary>Null for the first transition, when the instruction is created.</summary>
    public required PaymentInstructionStatus? From { get; init; }

    public required PaymentInstructionStatus To { get; init; }

    public required int StatusVersion { get; init; }

    public required string Reason { get; init; }

    public required string Actor { get; init; }

    public required DateTime OccurredAtUtc { get; init; }
}
