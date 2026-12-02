using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using MockPaymentService.Configuration;

namespace MockPaymentService.Security;

/// <summary>Sets up token checking and the scope policies for the mock Payment Service.</summary>
internal static class SecuritySetup
{
    /// <summary>
    /// Registers JWT bearer authentication against Keycloak, one policy per payment scope, and a fallback that
    /// requires a valid token for anything without its own policy (the /admin and health endpoints opt out with
    /// <c>AllowAnonymous</c>).
    /// </summary>
    public static IServiceCollection AddPaymentServiceSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>>((jwt, auth) => ConfigureJwtBearer(jwt, auth.Value));

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthorizationPolicies.SubmitPayments, policy => RequireScope(policy, PaymentScopes.Submit))
            .AddPolicy(AuthorizationPolicies.ReadPayments, policy => RequireScope(policy, PaymentScopes.Read))
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }

    /// <summary>
    /// Tells the JWT handler which tokens to accept: issued by our Keycloak realm (issuer), meant for the Payment Service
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

        // Keep claim names as they are in the token (scope) instead of renaming them to long Microsoft URIs.
        jwt.MapInboundClaims = false;
        jwt.TokenValidationParameters.ValidAudience = auth.Audience;
        jwt.TokenValidationParameters.ValidateAudience = true;
        jwt.TokenValidationParameters.ValidateIssuer = true;
        jwt.TokenValidationParameters.ValidateLifetime = true;
    }

    /// <summary>A valid token that also carries <paramref name="scope"/>; a valid token without it gets 403.</summary>
    private static void RequireScope(AuthorizationPolicyBuilder policy, string scope) =>
        policy.RequireAuthenticatedUser().RequireAssertion(context => ScopeClaim.HasScope(context.User, scope));
}
