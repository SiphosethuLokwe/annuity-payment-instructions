namespace PaymentInstructions.Presentation.Api.Security;

/// <summary>The names of the API's authorization policies, defined in <c>SecurityRegistration</c>.</summary>
public static class AuthorizationPolicies
{
    /// <summary>Read the status endpoints. Needs scope <c>payment-instructions.read</c>.</summary>
    public const string StatusRead = "StatusRead";
    /// <summary>Resolve a ManualReview instruction, or cancel one for correction. Needs scope <c>payment-instructions.review</c>.</summary>
    public const string ManualReview = "ManualReview";
}
