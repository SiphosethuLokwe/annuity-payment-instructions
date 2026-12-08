using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.Domain.Interfaces;

/// <summary>The calls we make to the external Payment Service: send a payment, ask what happened to one, and cancel one.</summary>
/// <remarks>
/// Implemented by <c>PaymentServiceClient</c>, which adds the Keycloak token and turns every HTTP status code into
/// one of a few outcomes, so the handlers decide on outcomes, not on raw status codes.
/// </remarks>
public interface IPaymentServiceClient
{
    /// <summary>Sends the instruction with its reference as the Idempotency-Key. Classifies every HTTP outcome instead of throwing.</summary>
    /// <remarks>Called by <c>SubmitDueInstructionsHandler</c>. Never retried automatically: a resend is decided by the handler.</remarks>
    Task<SubmissionOutcome> SubmitAsync(PaymentSubmission submission, CancellationToken cancellationToken);

    /// <summary>
    /// Asks <c>GET /payments/{reference}</c> whether the payment went through. Returns Succeeded, Failed, NotFound
    /// (never received) or Inconclusive (couldn't tell). Classifies instead of throwing.
    /// </summary>
    /// <remarks>
    /// Called by <c>ReconcileInstructionsHandler</c> for Unknown instructions. Safe to retry because it only reads,
    /// so the HTTP pipeline retries it a couple of times on its own.
    /// </remarks>
    Task<StatusLookup> GetStatusAsync(string reference, CancellationToken cancellationToken);

    /// <summary>
    /// Asks <c>POST /payments/{reference}/cancel</c> to stop a payment the Payment Service accepted. Returns Cancelled,
    /// Refused, NotFound or Inconclusive. Classifies instead of throwing.
    /// </summary>
    /// <remarks>
    /// Called by <c>ReconcileInstructionsHandler</c> for CancelRequested instructions. A cancel is idempotent, so an
    /// Inconclusive answer is followed by the same call later.
    /// </remarks>
    Task<CancelOutcome> CancelAsync(string reference, CancellationToken cancellationToken);
}
