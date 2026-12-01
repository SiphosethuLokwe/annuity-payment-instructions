using Gateway.Configuration;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Gateway.Security;

/// <summary>Sets up token checking and the scope policies for the gateway.</summary>
internal static class SecuritySetup
{
    /// <summary>
    /// Registers JWT bearer authentication against Keycloak, the two scope policies the routes refer to, and a
    /// fallback policy that requires a valid token for anything that has no policy of its own.
    /// </summary>
    /// <remarks>
    /// Called from <c>Program.Build</c>. The fallback makes it deny by default: a route added to config without
    /// a policy still needs a valid token.
    /// </remarks>
    public static IServiceCollection AddGatewaySecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<RejectionLoggingJwtBearerEvents>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>>((jwt, auth) => ConfigureJwtBearer(jwt, auth.Value));

        // The policy names are what the routes in appsettings.json refer to ("AuthorizationPolicy").
        services.AddAuthorizationBuilder()
            .AddPolicy(AuthorizationPolicies.StatusRead, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => ScopeClaim.HasScope(context.User, GatewayScopes.StatusRead)))
            .AddPolicy(AuthorizationPolicies.ManualReview, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => ScopeClaim.HasScope(context.User, GatewayScopes.ManualReview)))
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }

    /// <summary>
    /// Tells the JWT handler which tokens to accept: issued by our Keycloak realm (issuer), meant for this API
    /// (audience), not expired (lifetime), and signed with one of the keys Keycloak publishes.
    /// </summary>
    private static void ConfigureJwtBearer(JwtBearerOptions jwt, AuthOptions auth)
    {
        jwt.Authority = auth.Authority;
        jwt.Audience = auth.Audience;
        jwt.RequireHttpsMetadata = auth.RequireHttpsMetadata;
        if (!string.IsNullOrWhiteSpace(auth.MetadataAddress))
        {
            jwt.MetadataAddress = auth.MetadataAddress;
        }

        // Keep claim names as they are in the token (scope, azp) instead of renaming them to long Microsoft URIs.
        jwt.MapInboundClaims = false;
        // Log why a request was refused (401/403), without logging the token.
        jwt.EventsType = typeof(RejectionLoggingJwtBearerEvents);
        jwt.TokenValidationParameters.ValidAudience = auth.Audience;
        jwt.TokenValidationParameters.ValidateAudience = true;
        jwt.TokenValidationParameters.ValidateIssuer = true;
        jwt.TokenValidationParameters.ValidateLifetime = true;
    }
}
