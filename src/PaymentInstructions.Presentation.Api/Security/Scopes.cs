namespace PaymentInstructions.Presentation.Api.Security;

/// <summary>The OAuth scopes this API accepts, and how to check them.</summary>
public static class Scopes
{
    /// <summary>The token claim that holds the scopes.</summary>
    public const string ClaimType = "scope";
    public const string PaymentInstructionsRead = "payment-instructions.read";
    public const string PaymentInstructionsReview = "payment-instructions.review";

    /// <summary>Keycloak sends scopes as one space-delimited claim.</summary>
    /// <remarks>
    /// Splits and compares whole words, exactly (case-sensitive), so <c>payment-instructions.read</c> doesn't match a
    /// scope that only contains it as part of a longer name.
    /// </remarks>
    public static bool Contains(string? scopeClaim, string scope) =>
        scopeClaim is not null && scopeClaim.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(scope, StringComparer.Ordinal);
}
