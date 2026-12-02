using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Interfaces.Exceptions;
using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.Application.Thirdparty.EligibilityApi.Clients;

/// <summary>
/// A stand-in for the annuity system's "may this annuity be paid?" check (assumption A5: that check belongs to the
/// annuity domain, not to us). Every annuity is eligible unless its id is listed in <see cref="EligibilityStubOptions"/>.
/// </summary>
/// <remarks>
/// Used by <c>CreateInstructionFromInboxHandler</c> before it creates an instruction. The listed ids let you
/// demonstrate each path by hand: ANN-200001 is suspended (rejected), ANN-404404 is unknown (rejected) and
/// ANN-503503 makes the "annuity system is down" case happen (the inbox message is retried later).
/// A real HTTP client would replace this class without changing the handler.
/// </remarks>
internal sealed class StubAnnuityEligibilityService(IOptions<EligibilityStubOptions> options, ILogger<StubAnnuityEligibilityService> logger)
    : IAnnuityEligibilityService
{
    private readonly EligibilityStubOptions _options = options.Value;

    /// <summary>
    /// Returns Eligible, NotEligible (suspended) or NotFound for the annuity, or throws
    /// <see cref="EligibilityUnavailableException"/> to simulate the annuity system being unreachable.
    /// </summary>
    /// <remarks>
    /// The exception is the "try again later" signal: the handler leaves the inbox message Received and schedules a
    /// retry, instead of rejecting an annuity that may well be fine.
    /// </remarks>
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
