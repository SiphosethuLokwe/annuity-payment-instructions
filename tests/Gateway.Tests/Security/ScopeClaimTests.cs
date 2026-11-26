using System.Security.Claims;
using Gateway.Security;

namespace Gateway.Tests.Security;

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
