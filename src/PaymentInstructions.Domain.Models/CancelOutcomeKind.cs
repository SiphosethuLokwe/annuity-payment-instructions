namespace PaymentInstructions.Domain.Models;

/// <summary>The kinds of answer a cancel call can give. See <see cref="CancelOutcome"/>.</summary>
public enum CancelOutcomeKind
{
    /// <summary>The Payment Service confirmed it is cancelled (also when it already was).</summary>
    Cancelled = 1,

    /// <summary>The Payment Service answered and refused (for example the payment run has started).</summary>
    Refused = 2,

    /// <summary>The Payment Service has no payment for this reference, which shouldn't happen for a Succeeded instruction.</summary>
    NotFound = 3,

    /// <summary>No clear answer (timeout, 5xx, no token). Cancelling is idempotent, so it is simply tried again.</summary>
    Inconclusive = 4,
}
