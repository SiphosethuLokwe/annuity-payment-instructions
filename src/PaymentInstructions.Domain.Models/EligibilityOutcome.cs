namespace PaymentInstructions.Domain.Models;

/// <summary>The annuity system's answer about one annuity. "Couldn't reach it" is not here: that is an exception.</summary>
public enum EligibilityOutcome
{
    Eligible = 1,
    NotEligible = 2,
    NotFound = 3,
}
