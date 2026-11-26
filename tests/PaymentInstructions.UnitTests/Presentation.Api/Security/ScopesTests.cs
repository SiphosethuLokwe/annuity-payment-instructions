using PaymentInstructions.Presentation.Api.Security;

namespace PaymentInstructions.UnitTests.Presentation.Api.Security;

public sealed class ScopesTests
{
    [Theory]
    [InlineData("payment-instructions.read", true)]
    [InlineData("openid payment-instructions.read profile", true)]
    [InlineData("payment-instructions.readwrite", false)]
    [InlineData("payment-instructions.write", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Contains_ScopeClaim_MatchesWholeScopesOnly(string? claim, bool expected)
    {
        Assert.Equal(expected, Scopes.Contains(claim, Scopes.PaymentInstructionsRead));
    }
}
