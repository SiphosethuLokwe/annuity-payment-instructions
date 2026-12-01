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
