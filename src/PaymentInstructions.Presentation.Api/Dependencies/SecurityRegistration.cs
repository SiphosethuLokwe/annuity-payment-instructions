using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Presentation.Api.Security;

namespace PaymentInstructions.Presentation.Api.Dependencies;

/// <summary>
/// The gateway already checked the token; the service checks it again (defence in depth), so a caller that
/// reaches the service directly from inside the network still needs a valid, correctly scoped token.
/// </summary>
internal static class SecurityRegistration
{
    /// <summary>
    /// JWT bearer authentication against Keycloak, and the two authorization policies: <c>StatusRead</c> (scope
    /// <c>payment-instructions.read</c>) and <c>ManualReview</c> (scope <c>payment-instructions.review</c>).
    /// </summary>
    /// <remarks>
    /// Called by <c>Program.BuildAsync</c>. The token's issuer, audience and expiry are all checked, with 30 seconds
    /// of allowed clock difference. <c>MapInboundClaims = false</c> keeps the claim names as Keycloak sends them
    /// (<c>scope</c>, <c>azp</c>, <c>sub</c>) instead of renaming them to long Microsoft claim URIs. Settings are
    /// validated at startup, so a missing authority stops the service instead of letting every request fail.
    /// No token: 401. Token without the scope: 403.
    /// </remarks>
    public static IServiceCollection AddStatusApiSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthOptions>().Bind(configuration.GetSection(AuthOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>>((jwt, auth) =>
            {
                jwt.Authority = auth.Value.Authority;
                jwt.MetadataAddress = auth.Value.MetadataAddress ?? string.Empty;
                jwt.Audience = auth.Value.Audience;
                jwt.RequireHttpsMetadata = auth.Value.RequireHttpsMetadata;
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters.ValidateIssuer = true;
                jwt.TokenValidationParameters.ValidateAudience = true;
                jwt.TokenValidationParameters.ValidateLifetime = true;
                jwt.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthorizationPolicies.StatusRead, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => Scopes.Contains(context.User.FindFirst(Scopes.ClaimType)?.Value, Scopes.PaymentInstructionsRead)))
            .AddPolicy(AuthorizationPolicies.ManualReview, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => Scopes.Contains(context.User.FindFirst(Scopes.ClaimType)?.Value, Scopes.PaymentInstructionsReview)));

        return services;
    }
}
