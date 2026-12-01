using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace MockPaymentService.Tests.Support;

/// <summary>
/// Runs the mock Payment Service in memory for tests, with a fake clock and a local test signing key instead of
/// Keycloak.
/// </summary>
/// <remarks>
/// The fake clock (<c>FakeTimeProvider</c>) lets tests skip the slow and timeout delays instantly instead of really
/// waiting.
/// </remarks>
public sealed class MockPaymentServiceFactory : WebApplicationFactory<Program>
{
    /// <summary>
    /// The clock the mock uses; tests move it forward with <c>Advance</c>.
    /// </summary>
    public FakeTimeProvider TimeProvider { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(TimeProvider);
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, UseTestSigningKey);
        });
    }

    /// <summary>
    /// Makes the JWT check trust <see cref="TestTokens"/> instead of downloading keys from Keycloak.
    /// </summary>
    private static void UseTestSigningKey(JwtBearerOptions options)
    {
        OpenIdConnectConfiguration configuration = new() { Issuer = TestTokens.Issuer };
        configuration.SigningKeys.Add(TestTokens.SigningKey);
        options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
        options.TokenValidationParameters.ValidIssuer = TestTokens.Issuer;
        options.TokenValidationParameters.IssuerSigningKey = TestTokens.SigningKey;
    }
}
