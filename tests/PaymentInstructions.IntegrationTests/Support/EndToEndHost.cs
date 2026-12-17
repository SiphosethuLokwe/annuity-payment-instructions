using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using PaymentInstructions.Application.Authentication.Interfaces;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Presentation.Api;

namespace PaymentInstructions.IntegrationTests.Support;

/// <summary>
/// The real host against a real SQL Server database and the real mock Payment Service. Workers are off so the
/// test drives each step itself, in order, and can assert between steps.
/// </summary>
public sealed class EndToEndHost(string connectionString, HttpMessageHandler paymentServiceHandler, IReadOnlyDictionary<string, string?>? overrides = null)
    : WebApplicationFactory<Program>
{
    /// <summary>
    /// Every event the outbox job published during the test.
    /// </summary>
    internal CapturingEventPublisher Publisher { get; } = new();

    /// <summary>
    /// Short timeouts and backoff so the test runs in seconds, events captured instead of sent to Kafka, a fixed
    /// token instead of Keycloak, and the Payment Service HTTP client wired straight to the in-process mock.
    /// </summary>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration(config =>
        {
            Dictionary<string, string?> settings = StatusApiFactory.BaseSettings(connectionString);
            settings["PaymentService:BaseAddress"] = "http://mock-payment-service/";
            settings["PaymentService:AttemptTimeout"] = "00:00:00.500";
            settings["RetryBackoff:BaseDelay"] = "00:00:00.010";
            settings["RetryBackoff:JitterFraction"] = "0";
            foreach ((string key, string? value) in overrides ?? new Dictionary<string, string?>())
            {
                settings[key] = value;
            }

            config.AddInMemoryCollection(settings);
        });
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IEventPublisher>(Publisher);
            services.AddSingleton<IAuthenticationClient, StaticAuthenticationClient>();
            services.Configure<HttpClientFactoryOptions>(PaymentClientConstants.HttpClientName, options =>
                options.HttpMessageHandlerBuilderActions.Add(handlerBuilder => handlerBuilder.PrimaryHandler = paymentServiceHandler));
        });
    }
}
