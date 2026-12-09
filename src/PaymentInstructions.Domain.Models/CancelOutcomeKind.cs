namespace PaymentInstructions.Domain.Models;

/// <summary>The kinds of answer a cancel call can give. See <see cref="CancelOutcome"/>.</summary>
public enum CancelOutcomeKind
{
    /// <summary>The Payment Service confirmed it is cancelled (also when it already was).</summary>
    Cancelled = 1,

    /// <summary>The Payment Service answered and refused (for example the payment run has started).</summary>
    Refused = 2,

    /// <summary>
    /// Nothing live to cancel: the Payment Service has no payment for this reference (404), or holds it as rejected
    /// (PAYMENT_NOT_ACTIVE). Contradicts our Succeeded record, but nothing can be paid by it.
    /// </summary>
    NotLive = 3,

    /// <summary>No clear answer (timeout, 5xx, no token). Cancelling is idempotent, so it is simply tried again.</summary>
    Inconclusive = 4,
}
