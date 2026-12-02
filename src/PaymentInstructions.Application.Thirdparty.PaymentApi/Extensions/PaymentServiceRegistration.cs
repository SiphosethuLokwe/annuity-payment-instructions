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

/// <summary>Registers the Payment Service client and its resilience pipeline with dependency injection.</summary>
public static class PaymentServiceRegistration
{
    /// <summary>The name of the resilience pipeline; it shows up in Polly's logs and metrics.</summary>
    public const string PipelineName = "payment-service";

    /// <summary>
    /// Retry (GET only) → circuit breaker → per-attempt timeout. POST is never retried in process: a
    /// retried POST would hide an unknown outcome. Retrying submissions is the workflow's job, after the
    /// state has been recorded.
    /// </summary>
    /// <remarks>
    /// Called by <c>DependencyRegistration</c> (Presentation.Api), which then adds the bearer token handler.
    /// Binds and validates <see cref="PaymentServiceOptions"/> on start, so a missing base address stops the app.
    /// </remarks>
    public static IHttpClientBuilder AddPaymentApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PaymentServiceOptions>().Bind(configuration.GetSection(PaymentServiceOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        return services.AddPaymentServiceHttpClient();
    }

    /// <summary>
    /// Registers <see cref="PaymentServiceClient"/> as a typed <c>HttpClient</c> with the resilience pipeline, without
    /// binding options.
    /// </summary>
    /// <remarks>
    /// Split from <see cref="AddPaymentApi"/> so <c>PaymentServiceClientTests</c> can build the real pipeline with a
    /// fake HTTP handler underneath.
    /// </remarks>
    public static IHttpClientBuilder AddPaymentServiceHttpClient(this IServiceCollection services)
    {
        IHttpClientBuilder builder = services.AddHttpClient<IPaymentServiceClient, PaymentServiceClient>((provider, http) =>
        {
            PaymentServiceOptions options = provider.GetRequiredService<IOptions<PaymentServiceOptions>>().Value;
            http.BaseAddress = options.BaseAddress;

            // HttpClient's own 100 s timeout is switched off; the pipeline's per-attempt timeout is the one that counts.
            http.Timeout = Timeout.InfiniteTimeSpan;
        });

        builder.AddResilienceHandler(PipelineName, (pipeline, context) =>
        {
            PaymentServiceOptions options = context.ServiceProvider.GetRequiredService<IOptions<PaymentServiceOptions>>().Value;
            IPaymentInstructionMetrics metrics = context.ServiceProvider.GetRequiredService<IPaymentInstructionMetrics>();

            // 1. Retry: only GETs (status checks), only transient errors, with a growing, jittered wait.
            //    Polly needs at least 1 attempt configured, so StatusRetries = 0 is handled in ShouldHandle instead.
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

            // 2. Circuit breaker: if too many calls fail, stop calling for a while (BrokenCircuitException, which the
            //    client reports as CIRCUIT_OPEN) instead of piling onto a service that is down. The open/closed state
            //    is exported as a metric for alerting.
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

            // 3. Timeout per attempt (innermost), so each retry gets its own full time (TimeoutRejectedException).
            pipeline.AddTimeout(options.AttemptTimeout);
        });

        return builder;
    }
}
