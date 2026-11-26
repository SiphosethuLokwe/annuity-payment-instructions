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
    public static Dictionary<string, string?> BaseSettings(string connectionString = "Server=unused;Database=unused") => new()
    {
        ["ConnectionStrings:PaymentInstructions"] = connectionString,
        ["Workers:Enabled"] = "false",
        ["Workers:ConsumerEnabled"] = "false",
        ["Auth:Authority"] = TestTokens.Issuer,
        ["OAuthClient:ClientSecret"] = "test-secret",
        ["Kafka:BootstrapServers"] = "localhost:1",
    };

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
