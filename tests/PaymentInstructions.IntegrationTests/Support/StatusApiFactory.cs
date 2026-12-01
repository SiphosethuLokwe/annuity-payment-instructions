using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Presentation.Api;

namespace PaymentInstructions.IntegrationTests.Support;

/// <summary>The real host with workers off, a fake read store and JwtBearer trusting the test key.</summary>
public sealed class StatusApiFactory : WebApplicationFactory<Program>
{
    /// <summary>
    /// The settings every test host starts from: background workers and the Kafka consumer off (tests run each step
    /// themselves), a test issuer, and dummy values for secrets that would otherwise come from Vault.
    /// </summary>
    public static Dictionary<string, string?> BaseSettings(string connectionString = "Server=unused;Database=unused") => new()
    {
        ["ConnectionStrings:PaymentInstructions"] = connectionString,
        ["Workers:Enabled"] = "false",
        ["Workers:ConsumerEnabled"] = "false",
        ["Auth:Authority"] = TestTokens.Issuer,
        ["OAuthClient:ClientSecret"] = "test-secret",
        ["Kafka:BootstrapServers"] = "localhost:1",
    };

    /// <summary>
    /// Swaps in <see cref="FakeReadStore"/> and makes token validation trust the test key.
    /// </summary>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(BaseSettings()));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IPaymentInstructionReadStore, FakeReadStore>();
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, TestTokens.TrustTestKey);
        });
    }
}
