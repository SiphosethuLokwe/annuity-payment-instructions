namespace PaymentInstructions.Domain.Models;

public sealed record EligibilityResult
{
    public required EligibilityOutcome Outcome { get; init; }

    public string? Reason { get; init; }
}
