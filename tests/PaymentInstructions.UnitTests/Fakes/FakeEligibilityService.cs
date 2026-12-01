using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Interfaces.Exceptions;
using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.UnitTests.Fakes;

/// <summary>
/// Stands in for the annuity system's eligibility check. Tests set the answer, or make it unreachable.
/// </summary>
internal sealed class FakeEligibilityService : IAnnuityEligibilityService
{
    /// <summary>
    /// The answer to return; eligible by default.
    /// </summary>
    public EligibilityResult Result { get; set; } = new() { Outcome = EligibilityOutcome.Eligible };

    /// <summary>
    /// When true, the check throws as if the annuity system were down.
    /// </summary>
    public bool Unavailable { get; set; }

    public Task<EligibilityResult> CheckAsync(string annuityId, CancellationToken cancellationToken) =>
        Unavailable
            ? throw new EligibilityUnavailableException("Annuity domain unreachable.")
            : Task.FromResult(Result);
}
