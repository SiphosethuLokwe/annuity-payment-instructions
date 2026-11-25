using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace MockPaymentService.Tests.Support;

public sealed class MockPaymentServiceFactory : WebApplicationFactory<Program>
{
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

    private static void UseTestSigningKey(JwtBearerOptions options)
    {
        OpenIdConnectConfiguration configuration = new() { Issuer = TestTokens.Issuer };
        configuration.SigningKeys.Add(TestTokens.SigningKey);
        options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
        options.TokenValidationParameters.ValidIssuer = TestTokens.Issuer;
        options.TokenValidationParameters.IssuerSigningKey = TestTokens.SigningKey;
    }
}
