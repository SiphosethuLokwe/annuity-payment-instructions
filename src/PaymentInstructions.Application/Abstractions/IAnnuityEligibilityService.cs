namespace PaymentInstructions.Application.Abstractions;

public interface IAnnuityEligibilityService
{
    /// <summary>Throws <see cref="EligibilityUnavailableException"/> when the annuity domain cannot be reached.</summary>
    Task<EligibilityResult> CheckAsync(string annuityId, CancellationToken cancellationToken);
}
