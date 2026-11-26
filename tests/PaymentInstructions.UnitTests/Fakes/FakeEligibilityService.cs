using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Interfaces.Exceptions;
using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.UnitTests.Fakes;

internal sealed class FakeEligibilityService : IAnnuityEligibilityService
{
    public EligibilityResult Result { get; set; } = new() { Outcome = EligibilityOutcome.Eligible };

    public bool Unavailable { get; set; }

    public Task<EligibilityResult> CheckAsync(string annuityId, CancellationToken cancellationToken) =>
        Unavailable
            ? throw new EligibilityUnavailableException("Annuity domain unreachable.")
            : Task.FromResult(Result);
}
