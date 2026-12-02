namespace PaymentInstructions.Domain.Entities;

/// <summary>
/// Append-only: one row per inconclusive status check, written in the same transaction as the instruction's
/// new attempt count. Status changes live in <see cref="PaymentInstructionAudit"/>; these rows show what
/// happened while the status stood still.
/// </summary>
/// <remarks>
/// Created by <c>PaymentInstructionsDbContext.SaveChangesAsync</c> from each <see cref="StatusCheck"/> recorded by
/// <c>PaymentInstruction.MarkReconciliationInconclusive</c>. Without it, ten failed checks would leave no trace
/// apart from a counter.
/// </remarks>
public sealed class PaymentInstructionStatusCheck
{
    public long Id { get; init; }

    public required Guid PaymentInstructionId { get; init; }

    /// <summary>Which check this was (1, 2, 3...). After the limit the instruction goes to ManualReview.</summary>
    public required int Attempt { get; init; }

    /// <summary>Why it was inconclusive, for example a timeout or <c>MISSING_PAYMENT_ID</c>. Cut to 100 characters.</summary>
    public required string OutcomeCode { get; init; }

    public required string Actor { get; init; }

    public required string? TraceId { get; init; }

    public required DateTime CheckedAtUtc { get; init; }
}
