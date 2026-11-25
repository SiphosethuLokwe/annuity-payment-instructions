using PaymentInstructions.Application.Abstractions;

namespace PaymentInstructions.Application.Tests.Fakes;

internal sealed class FakeEligibilityService : IAnnuityEligibilityService
{
    public EligibilityResult Result { get; set; } = new() { Outcome = EligibilityOutcome.Eligible };

    public bool Unavailable { get; set; }

    public Task<EligibilityResult> CheckAsync(string annuityId, CancellationToken cancellationToken) =>
        Unavailable
            ? throw new EligibilityUnavailableException("Annuity domain unreachable.")
            : Task.FromResult(Result);
}
