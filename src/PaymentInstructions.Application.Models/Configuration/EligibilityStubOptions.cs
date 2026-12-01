namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>Assumption A5: eligibility belongs to the annuity domain; stubbed here. Every annuity is eligible unless listed.</summary>
public sealed record EligibilityStubOptions
{
    public const string SectionName = "EligibilityStub";

    /// <summary>Annuities the stub reports as suspended (NotEligible), so the activation is rejected.</summary>
    public IReadOnlyList<string> SuspendedAnnuityIds { get; init; } = ["ANN-200001"];

    /// <summary>Annuities the stub reports as not found, so the activation is rejected.</summary>
    public IReadOnlyList<string> UnknownAnnuityIds { get; init; } = ["ANN-404404"];

    /// <summary>Simulates the annuity domain being down, to demonstrate the inbox retry.</summary>
    public IReadOnlyList<string> UnavailableAnnuityIds { get; init; } = ["ANN-503503"];
}
