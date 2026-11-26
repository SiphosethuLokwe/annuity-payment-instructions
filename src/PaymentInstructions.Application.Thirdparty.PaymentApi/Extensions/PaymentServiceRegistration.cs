using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Clients;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Observability.Metrics;
using Polly;

namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Extensions;

public static class PaymentServiceRegistration
{
    public const string PipelineName = "payment-service";

    /// <summary>
    /// Retry (GET only) → circuit breaker → per-attempt timeout. POST is never retried in process: a
    /// retried POST would hide an unknown outcome. Retrying submissions is the workflow's job, after the
    /// state has been recorded.
    /// </summary>
    public static IHttpClientBuilder AddPaymentApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PaymentServiceOptions>().Bind(configuration.GetSection(PaymentServiceOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        return services.AddPaymentServiceHttpClient();
    }

    public static IHttpClientBuilder AddPaymentServiceHttpClient(this IServiceCollection services)
    {
        IHttpClientBuilder builder = services.AddHttpClient<IPaymentServiceClient, PaymentServiceClient>((provider, http) =>
        {
            PaymentServiceOptions options = provider.GetRequiredService<IOptions<PaymentServiceOptions>>().Value;
            http.BaseAddress = options.BaseAddress;
            http.Timeout = Timeout.InfiniteTimeSpan;
        });

        builder.AddResilienceHandler(PipelineName, (pipeline, context) =>
        {
            PaymentServiceOptions options = context.ServiceProvider.GetRequiredService<IOptions<PaymentServiceOptions>>().Value;
            IPaymentInstructionMetrics metrics = context.ServiceProvider.GetRequiredService<IPaymentInstructionMetrics>();

            pipeline.AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = Math.Max(1, options.StatusRetries),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = options.StatusRetryBaseDelay,
                ShouldHandle = args => ValueTask.FromResult(
                    options.StatusRetries > 0
                    && args.Context.GetRequestMessage()?.Method == HttpMethod.Get
                    && HttpClientResiliencePredicates.IsTransient(args.Outcome)),
            });

            pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                FailureRatio = options.CircuitFailureRatio,
                SamplingDuration = options.CircuitSamplingDuration,
                MinimumThroughput = options.CircuitMinimumThroughput,
                BreakDuration = options.CircuitBreakDuration,
                OnOpened = _ =>
                {
                    metrics.SetCircuitBreakerOpen(true);
                    return ValueTask.CompletedTask;
                },
                OnClosed = _ =>
                {
                    metrics.SetCircuitBreakerOpen(false);
                    return ValueTask.CompletedTask;
                },
            });

            pipeline.AddTimeout(options.AttemptTimeout);
        });

        return builder;
    }
}
