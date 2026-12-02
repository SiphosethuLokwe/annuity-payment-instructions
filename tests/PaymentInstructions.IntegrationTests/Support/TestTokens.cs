using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace PaymentInstructions.IntegrationTests.Support;

/// <summary>Signs tokens with a test key; the factories configure JwtBearer to trust exactly this key and issuer.</summary>
internal static class TestTokens
{
    public const string Issuer = "https://test-issuer/realms/annuities";
    public const string StatusApiAudience = "payment-instruction-api";
    public const string PaymentServiceAudience = "payment-service";

    public static SymmetricSecurityKey SigningKey { get; } = new(Encoding.UTF8.GetBytes("test-signing-key-that-is-long-enough-for-hs256-0123456789"));

    /// <summary>
    /// A signed token for the given audience and scopes. <paramref name="lifetime"/> can be negative to make an
    /// expired token.
    /// </summary>
    public static string Create(string audience, string scope, string clientId = "payment-status-reader", TimeSpan? lifetime = null)
    {
        DateTime now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Subject = new ClaimsIdentity([new Claim("azp", clientId), new Claim("scope", scope)]),
            IssuedAt = now.AddMinutes(-1),
            NotBefore = now.AddMinutes(-1),
            Expires = now + (lifetime ?? TimeSpan.FromMinutes(5)),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
        });
    }

    /// <summary>
    /// Points JWT validation at the test key and issuer instead of Keycloak's discovery document.
    /// </summary>
    public static void TrustTestKey(Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerOptions options)
    {
        options.Authority = null;
        options.MetadataAddress = string.Empty;
        options.Configuration = new Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectConfiguration { Issuer = Issuer };
        options.TokenValidationParameters.ValidIssuer = Issuer;
        options.TokenValidationParameters.IssuerSigningKey = SigningKey;
    }
}
