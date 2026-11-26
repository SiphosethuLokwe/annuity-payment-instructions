using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Interfaces.Exceptions;
using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.Application.Thirdparty.EligibilityApi.Clients;

internal sealed class StubAnnuityEligibilityService(IOptions<EligibilityStubOptions> options, ILogger<StubAnnuityEligibilityService> logger)
    : IAnnuityEligibilityService
{
    private readonly EligibilityStubOptions _options = options.Value;

    public Task<EligibilityResult> CheckAsync(string annuityId, CancellationToken cancellationToken)
    {
        logger.LogDebug("Checking eligibility of {AnnuityId}", annuityId);

        if (_options.UnavailableAnnuityIds.Contains(annuityId))
        {
            throw new EligibilityUnavailableException($"Annuity domain unavailable (simulated) for {annuityId}.");
        }

        if (_options.UnknownAnnuityIds.Contains(annuityId))
        {
            return Task.FromResult(new EligibilityResult { Outcome = EligibilityOutcome.NotFound });
        }

        if (_options.SuspendedAnnuityIds.Contains(annuityId))
        {
            return Task.FromResult(new EligibilityResult { Outcome = EligibilityOutcome.NotEligible, Reason = "Annuity is suspended." });
        }

        return Task.FromResult(new EligibilityResult { Outcome = EligibilityOutcome.Eligible });
    }
}
