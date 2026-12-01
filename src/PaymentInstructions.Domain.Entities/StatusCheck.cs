namespace PaymentInstructions.Domain.Entities;

/// <summary>A status check with the Payment Service that did not settle the outcome, so it changed no status.</summary>
public sealed record StatusCheck
{
    public required int Attempt { get; init; }

    public required string OutcomeCode { get; init; }

    public required string Actor { get; init; }

    public required DateTime CheckedAtUtc { get; init; }
}
