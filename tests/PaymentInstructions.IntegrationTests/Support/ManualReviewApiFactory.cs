using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Presentation.Api;

namespace PaymentInstructions.IntegrationTests.Support;

/// <summary>The real host against a real database, workers off, JwtBearer trusting the test key.</summary>
public sealed class ManualReviewApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    /// <summary>
    /// Uses the shared base settings with this test's database and makes token validation trust the test key.
    /// </summary>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(StatusApiFactory.BaseSettings(connectionString)));
        builder.ConfigureTestServices(services =>
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, TestTokens.TrustTestKey));
    }
}
