namespace PaymentInstructions.Application.Abstractions;

public sealed record EligibilityResult
{
    public required EligibilityOutcome Outcome { get; init; }

    public string? Reason { get; init; }
}
