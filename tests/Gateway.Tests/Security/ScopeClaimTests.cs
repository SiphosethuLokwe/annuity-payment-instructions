using System.Security.Claims;
using Gateway.Security;

namespace Gateway.Tests.Security;

/// <summary>
/// Unit tests for the gateway's <see cref="ScopeClaim"/> check.
/// </summary>
/// <remarks>
/// The <c>scope</c> claim is one space-separated string. These prove a scope only matches as a whole word:
/// <c>payment-instructions.readwrite</c> must not count as <c>payment-instructions.read</c>, which a simple
/// "contains" check would get wrong.
/// </remarks>
public sealed class ScopeClaimTests
{
    [Theory]
    [InlineData("payment-instructions.read", true)]
    [InlineData("openid payment-instructions.read", true)]
    [InlineData("payment-instructions.readwrite", false)]
    [InlineData("", false)]
    public void HasScope_ScopeClaimValue_MatchesWholeScopesOnly(string scopeClaim, bool expected)
    {
        ClaimsPrincipal user = new(new ClaimsIdentity([new Claim(ScopeClaim.ClaimType, scopeClaim)], "test"));

        Assert.Equal(expected, ScopeClaim.HasScope(user, GatewayScopes.StatusRead));
    }
}
