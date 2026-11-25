namespace PaymentInstructions.Application.Abstractions;

public enum StatusLookupKind
{
    Succeeded = 1,
    Failed = 2,

    /// <summary>The Payment Service never received this reference.</summary>
    NotFound = 3,

    /// <summary>The status could not be determined (service down, still processing).</summary>
    Inconclusive = 4,
}
