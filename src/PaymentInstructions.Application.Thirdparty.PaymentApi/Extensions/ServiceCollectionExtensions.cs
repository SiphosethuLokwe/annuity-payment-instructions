using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.HttpService.Extensions;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Interfaces;
using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Extensions;

/// <summary>Registers the Payment Service client with dependency injection.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// The client factory plus the named resilient client: GET status checks retried, POSTs never; circuit breaker
    /// (its state exported as a gauge); per-attempt timeout.
    /// </summary>
    /// <remarks>
    /// Called by <c>DependencyRegistration</c> (Presentation.Api). Binds and validates <see cref="PaymentServiceOptions"/>
    /// on start, so a missing base address stops the app.
    /// </remarks>
    public static IServiceCollection AddPaymentClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PaymentServiceOptions>().Bind(configuration.GetSection(PaymentServiceOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        return services.AddPaymentClientWithoutOptions();
    }

    /// <summary>Everything except binding the options, so tests can supply <see cref="PaymentServiceOptions"/> themselves.</summary>
    internal static IServiceCollection AddPaymentClientWithoutOptions(this IServiceCollection services) =>
        services
            .AddSingleton<IPaymentClientFactory, PaymentClientFactory>()
            .AddResilientHttpClient(PaymentClientConstants.HttpClientName, (provider, options) =>
            {
                PaymentServiceOptions paymentService = provider.GetRequiredService<IOptions<PaymentServiceOptions>>().Value;
                options.BaseAddress = paymentService.BaseAddress;
                options.Timeout = paymentService.AttemptTimeout;
                options.RetryCount = paymentService.StatusRetries;
                options.RetryBaseDelay = paymentService.StatusRetryBaseDelay;
                options.CircuitBreakerFailureRatio = paymentService.CircuitFailureRatio;
                options.CircuitBreakerSamplingDuration = paymentService.CircuitSamplingDuration;
                options.CircuitBreakerMinimumThroughput = paymentService.CircuitMinimumThroughput;
                options.CircuitBreakerDuration = paymentService.CircuitBreakDuration;
                options.OnCircuitStateChanged = (sp, open) => sp.GetRequiredService<IPaymentInstructionMetrics>().SetCircuitBreakerOpen(open);
            });
}
