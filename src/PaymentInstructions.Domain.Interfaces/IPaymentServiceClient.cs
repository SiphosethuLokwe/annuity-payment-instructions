using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.Domain.Interfaces;

public interface IPaymentServiceClient
{
    /// <summary>Sends the instruction with its reference as the Idempotency-Key. Classifies every HTTP outcome instead of throwing.</summary>
    Task<SubmissionOutcome> SubmitAsync(PaymentSubmission submission, CancellationToken cancellationToken);

    Task<StatusLookup> GetStatusAsync(string reference, CancellationToken cancellationToken);
}
