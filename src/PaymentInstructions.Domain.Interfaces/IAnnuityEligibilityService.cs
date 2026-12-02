using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.Domain.Interfaces;

/// <summary>
/// Asks the annuity system whether an annuity exists and may be paid, before an instruction is created.
/// </summary>
/// <remarks>
/// Used by <c>CreateInstructionFromInboxHandler</c>. In this project it is implemented by
/// <c>StubAnnuityEligibilityService</c>, which stands in for the real annuity system. Declared in the Domain layer
/// so the application code doesn't depend on how the call is made.
/// </remarks>
public interface IAnnuityEligibilityService
{
    /// <summary>
    /// Returns Eligible, NotEligible (with a reason) or NotFound.
    /// Throws <see cref="Exceptions.EligibilityUnavailableException"/> when the annuity domain cannot be reached.
    /// </summary>
    Task<EligibilityResult> CheckAsync(string annuityId, CancellationToken cancellationToken);
}
