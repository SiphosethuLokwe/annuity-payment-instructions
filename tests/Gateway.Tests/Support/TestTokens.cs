using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Gateway.Tests.Support;

/// <summary>
/// Mints signed JWTs for tests, shaped like Keycloak's (issuer, audience, <c>scope</c>, <c>azp</c>), signed with a
/// test key the gateway is told to trust.
/// </summary>
/// <remarks>
/// Lets each test choose the scope, client and audience to prove one rule at a time, without a running Keycloak.
/// </remarks>
internal static class TestTokens
{
    public const string Issuer = "https://test-issuer/realms/annuities";
    public const string GatewayAudience = "payment-instruction-api";
    public const string ReadScope = "payment-instructions.read";
    public const string ScopeClaimType = "scope";
    public const string AuthorizedPartyClaimType = "azp";
    public const string DefaultClientId = "client-communications";

    public static readonly SymmetricSecurityKey SigningKey =
        new(Encoding.UTF8.GetBytes("gateway-test-signing-key-0123456789-abcdefghij"));

    public static string Create(string scope = ReadScope, string clientId = DefaultClientId, string audience = GatewayAudience)
    {
        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = Issuer,
            Audience = audience,
            Subject = new ClaimsIdentity(
            [
                new Claim(ScopeClaimType, scope),
                new Claim(AuthorizedPartyClaimType, clientId),
            ]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
