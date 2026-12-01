namespace PaymentInstructions.Domain.Models;

/// <summary>The kinds of answer a status check can give. See <see cref="StatusLookup"/>.</summary>
public enum StatusLookupKind
{
    /// <summary>The Payment Service says it was paid.</summary>
    Succeeded = 1,

    /// <summary>The Payment Service says it refused the payment.</summary>
    Failed = 2,

    /// <summary>The Payment Service never received this reference.</summary>
    NotFound = 3,

    /// <summary>The status could not be determined (service down, still processing).</summary>
    Inconclusive = 4,
}
