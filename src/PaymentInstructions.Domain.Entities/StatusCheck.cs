namespace PaymentInstructions.Domain.Entities;

/// <summary>A status check with the Payment Service that did not settle the outcome, so it changed no status.</summary>
/// <remarks>
/// Recorded in memory by <c>PaymentInstruction.MarkReconciliationInconclusive</c> and held in
/// <c>RecordedChecks</c> until the next save, which writes it as a <see cref="PaymentInstructionStatusCheck"/> row.
/// </remarks>
public sealed record StatusCheck
{
    public required int Attempt { get; init; }

    public required string OutcomeCode { get; init; }

    public required string Actor { get; init; }

    public required DateTime CheckedAtUtc { get; init; }
}
