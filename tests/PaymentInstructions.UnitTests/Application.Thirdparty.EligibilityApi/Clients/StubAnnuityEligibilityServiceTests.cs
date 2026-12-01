using Microsoft.Extensions.Logging.Abstractions;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Thirdparty.EligibilityApi.Clients;
using PaymentInstructions.Domain.Interfaces.Exceptions;
using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.UnitTests.Application.Thirdparty.EligibilityApi.Clients;

/// <summary>
/// Unit tests for the stub eligibility service that stands in for the annuity system.
/// </summary>
/// <remarks>
/// Configured annuity ids give each outcome: ANN-200001 suspended (not eligible), ANN-404404 unknown, ANN-503503 an
/// outage; any other id is eligible. Demos and tests use these to trigger each path.
/// </remarks>
public sealed class StubAnnuityEligibilityServiceTests
{
    private readonly StubAnnuityEligibilityService _service = new(
        Microsoft.Extensions.Options.Options.Create(new EligibilityStubOptions
        {
            SuspendedAnnuityIds = ["ANN-200001"],
            UnknownAnnuityIds = ["ANN-404404"],
            UnavailableAnnuityIds = ["ANN-503503"],
        }),
        NullLogger<StubAnnuityEligibilityService>.Instance);

    [Fact]
    public async Task CheckAsync_OrdinaryAnnuity_IsEligible()
    {
        Assert.Equal(EligibilityOutcome.Eligible, (await _service.CheckAsync("ANN-100245", CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task CheckAsync_SuspendedAnnuity_IsNotEligibleWithAReason()
    {
        EligibilityResult result = await _service.CheckAsync("ANN-200001", CancellationToken.None);

        Assert.Equal(EligibilityOutcome.NotEligible, result.Outcome);
        Assert.NotNull(result.Reason);
    }

    [Fact]
    public async Task CheckAsync_UnknownAnnuity_IsNotFound()
    {
        Assert.Equal(EligibilityOutcome.NotFound, (await _service.CheckAsync("ANN-404404", CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task CheckAsync_SimulatedOutage_Throws()
    {
        await Assert.ThrowsAsync<EligibilityUnavailableException>(() => _service.CheckAsync("ANN-503503", CancellationToken.None));
    }
}
