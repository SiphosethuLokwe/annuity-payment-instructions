namespace PaymentInstructions.Presentation.Api.Security;

public static class Scopes
{
    public const string ClaimType = "scope";
    public const string PaymentInstructionsRead = "payment-instructions.read";
    public const string PaymentInstructionsReview = "payment-instructions.review";

    /// <summary>Keycloak sends scopes as one space-delimited claim.</summary>
    public static bool Contains(string? scopeClaim, string scope) =>
        scopeClaim is not null && scopeClaim.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(scope, StringComparer.Ordinal);
}
