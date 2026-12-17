using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Interfaces;

/// <summary>The calls we make to the external Payment Service: send a payment, ask what happened to one, and cancel one.</summary>
/// <remarks>
/// Implemented by <c>PaymentClient</c>, obtained from <see cref="IPaymentClientFactory"/>. It adds the Keycloak token
/// and turns every HTTP result into one of a few outcomes, so the handlers decide on outcomes, not raw status codes.
/// None of the methods throw for a Payment Service problem.
/// </remarks>
public interface IPaymentClient
{
    /// <summary>Sends the instruction with its reference as the Idempotency-Key. Never retried automatically: a resend is decided by the handler.</summary>
    Task<SubmissionOutcome> SubmitAsync(PaymentSubmission submission, CancellationToken cancellationToken);

    /// <summary>Asks whether the payment went through: Succeeded, Failed, NotFound (never received) or Inconclusive. Retried on transient errors (read-only).</summary>
    Task<StatusLookup> GetStatusAsync(string reference, CancellationToken cancellationToken);

    /// <summary>Asks to stop a payment: Cancelled, Refused, NotFound or Inconclusive. Idempotent, so Inconclusive is simply asked again later.</summary>
    Task<CancelOutcome> CancelAsync(string reference, CancellationToken cancellationToken);
}
