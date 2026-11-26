using System.Security.Claims;

namespace MockPaymentService.Security;

internal static class ScopeClaim
{
    public const string ClaimType = "scope";

    private const char Separator = ' ';

    public static bool HasScope(ClaimsPrincipal user, string scope) =>
        user.FindAll(ClaimType)
            .SelectMany(claim => claim.Value.Split(Separator, StringSplitOptions.RemoveEmptyEntries))
            .Contains(scope, StringComparer.Ordinal);
}
