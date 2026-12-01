namespace PaymentInstructions.Domain.Models;

/// <summary>The result of <c>IAnnuityEligibilityService.CheckAsync</c>: the outcome and, if not eligible, why.</summary>
public sealed record EligibilityResult
{
    public required EligibilityOutcome Outcome { get; init; }

    /// <summary>Why it isn't eligible (for example "Annuity is suspended."). Becomes the rejection detail.</summary>
    public string? Reason { get; init; }
}
