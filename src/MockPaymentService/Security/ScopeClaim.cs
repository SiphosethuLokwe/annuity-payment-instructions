using System.Security.Claims;

namespace MockPaymentService.Security;

/// <summary>Checks whether a token grants a given scope.</summary>
internal static class ScopeClaim
{
    public const string ClaimType = "scope";

    private const char Separator = ' ';

    /// <summary>
    /// True if the token's <c>scope</c> claim contains <paramref name="scope"/>.
    /// </summary>
    /// <remarks>
    /// Keycloak sends all of a token's scopes as one space-separated string, for example
    /// <c>"payments.submit payments.read"</c>, so the value is split before comparing. The match is
    /// exact and case-sensitive.
    /// </remarks>
    public static bool HasScope(ClaimsPrincipal user, string scope) =>
        user.FindAll(ClaimType)
            .SelectMany(claim => claim.Value.Split(Separator, StringSplitOptions.RemoveEmptyEntries))
            .Contains(scope, StringComparer.Ordinal);
}
