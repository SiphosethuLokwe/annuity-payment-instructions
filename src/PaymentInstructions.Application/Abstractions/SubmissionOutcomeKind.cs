namespace PaymentInstructions.Application.Abstractions;

public enum SubmissionOutcomeKind
{
    /// <summary>The Payment Service confirmed the payment.</summary>
    Accepted = 1,

    /// <summary>A business rejection. Sending the same request again would be rejected again.</summary>
    Rejected = 2,

    /// <summary>Not processed (connection refused, 5xx, circuit open). Safe to resend with the same key later.</summary>
    TransientFailure = 3,

    /// <summary>May have been processed (timeout, connection dropped after sending). Never resend before checking.</summary>
    Unknown = 4,
}
