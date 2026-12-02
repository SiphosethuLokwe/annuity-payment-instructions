using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace PaymentInstructions.IntegrationTests.Support;

/// <summary>The real mock Payment Service, in process, trusting the test signing key.</summary>
public sealed class MockPaymentServiceHost(TimeSpan timeoutDelay) : WebApplicationFactory<MockPaymentService.Program>
{
    /// <summary>
    /// Sets the audience and issuer the mock expects, how long it holds a "slow" or "process-then-timeout" response,
    /// and trusts the test signing key instead of Keycloak.
    /// </summary>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:Authority"] = TestTokens.Issuer,
            ["Auth:Audience"] = TestTokens.PaymentServiceAudience,
            ["MockBehaviour:TimeoutDelay"] = timeoutDelay.ToString(),
        }));
        builder.ConfigureServices(services => services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            OpenIdConnectConfiguration configuration = new() { Issuer = TestTokens.Issuer };
            configuration.SigningKeys.Add(TestTokens.SigningKey);
            options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
            options.TokenValidationParameters.ValidIssuer = TestTokens.Issuer;
            options.TokenValidationParameters.IssuerSigningKey = TestTokens.SigningKey;
        }));
    }
}
