using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MockPaymentService.Tests.Support;

internal static class TestTokens
{
    public const string Issuer = "https://test-issuer/realms/annuities";
    public const string PaymentServiceAudience = "payment-service";
    public const string ScopeClaimType = "scope";
    public const string AuthorizedPartyClaimType = "azp";
    public const string DefaultClientId = "payment-instruction-service";

    public static readonly SymmetricSecurityKey SigningKey =
        new(Encoding.UTF8.GetBytes("mock-payment-service-test-signing-key-0123456789"));

    public static string Create(string scope, string audience = PaymentServiceAudience, string clientId = DefaultClientId)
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
