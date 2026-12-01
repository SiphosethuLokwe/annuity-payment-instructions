namespace PaymentInstructions.Domain.Models;

/// <summary>
/// The four things a payment submission can end as. Which HTTP codes fall in which kind is decided in
/// <c>PaymentServiceClient</c>.
/// </summary>
public enum SubmissionOutcomeKind
{
    /// <summary>The Payment Service confirmed the payment.</summary>
    Accepted = 1,

    /// <summary>A business rejection. Sending the same request again would be rejected again.</summary>
    Rejected = 2,

    /// <summary>
    /// Not processed (connection refused, 503, 429, 408, 401/403, no token, circuit open). Safe to resend with the
    /// same key later. Other 5xx codes are <see cref="Unknown"/>, because the payment may have been made.
    /// </summary>
    TransientFailure = 3,

    /// <summary>May have been processed (timeout, connection dropped after sending). Never resend before checking.</summary>
    Unknown = 4,
}
