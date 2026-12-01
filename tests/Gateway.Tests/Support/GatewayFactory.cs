using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Gateway.Tests.Support;

/// <summary>
/// Runs the real gateway in memory (<c>WebApplicationFactory</c>) for tests.
/// </summary>
/// <remarks>
/// Points YARP at the <see cref="StubBackend"/>, sets the rate limit, captures logs, and swaps Keycloak for a local
/// test signing key so tests can mint their own tokens without a running Keycloak.
/// </remarks>
public sealed class GatewayFactory(string backendAddress, int permitLimit = 100) : WebApplicationFactory<Program>
{
    public const string DestinationAddressKey = "ReverseProxy:Clusters:payment-instructions:Destinations:primary:Address";
    public const string PermitLimitKey = "RateLimiting:PermitLimit";

    public CapturingLoggerProvider LoggerProvider { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(logging => logging.AddProvider(LoggerProvider));
        builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                [DestinationAddressKey] = backendAddress,
                [PermitLimitKey] = permitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
            }));
        builder.ConfigureServices(services =>
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, UseTestSigningKey));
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
