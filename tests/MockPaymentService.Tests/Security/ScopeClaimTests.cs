using System.Security.Claims;
using MockPaymentService.Security;

namespace MockPaymentService.Tests.Security;

public sealed class ScopeClaimTests
{
    [Theory]
    [InlineData("payments.submit", true)]
    [InlineData("openid payments.submit profile", true)]
    [InlineData("payments.read", false)]
    [InlineData("payments.submit.extra", false)]
    [InlineData("", false)]
    public void HasScope_ScopeClaimValue_MatchesWholeScopesOnly(string scopeClaim, bool expected)
    {
        ClaimsPrincipal user = new(new ClaimsIdentity([new Claim(ScopeClaim.ClaimType, scopeClaim)], "test"));

        Assert.Equal(expected, ScopeClaim.HasScope(user, PaymentScopes.Submit));
    }

    [Fact]
    public void HasScope_NoScopeClaim_ReturnsFalse()
    {
        ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));

        Assert.False(ScopeClaim.HasScope(user, PaymentScopes.Submit));
    }
}
