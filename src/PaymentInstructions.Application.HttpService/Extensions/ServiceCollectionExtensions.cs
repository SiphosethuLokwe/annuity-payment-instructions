using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.HttpService.Configuration;
using PaymentInstructions.Application.HttpService.Interfaces;
using Polly;

namespace PaymentInstructions.Application.HttpService.Extensions;

/// <summary>
/// THE place outgoing HTTP resilience is defined (TFG <c>Tfg.Http.ResilientClient</c>): every named client gets
/// retry (GET only) → circuit breaker → per-attempt timeout.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers a named <c>HttpClient</c> with the resilience pipeline, plus <see cref="IResilientHttpClientFactory"/>.
    /// </summary>
    /// <remarks>
    /// Deliberately differs from TFG's library in one way: only GET is retried. TFG retries any request on a 5xx, but a
    /// retried payment POST could pay twice; resending a submission is the workflow's decision, after the Unknown state
    /// has been saved. <paramref name="configure"/> gets the service provider so options can come from bound,
    /// validated configuration.
    /// </remarks>
    public static IServiceCollection AddResilientHttpClient(
        this IServiceCollection services, string name, Action<IServiceProvider, ResilientHttpClientOptions> configure)
    {
        services.AddOptions<ResilientHttpClientOptions>(name).Configure<IServiceProvider>((options, provider) => configure(provider, options));

        services.AddHttpClient(name, (provider, http) =>
            {
                ResilientHttpClientOptions options = Get(provider, name);
                http.BaseAddress = options.BaseAddress;

                // HttpClient's own 100 s timeout is switched off; the pipeline's per-attempt timeout is the one that counts.
                http.Timeout = Timeout.InfiniteTimeSpan;
            })
            .AddResilienceHandler(name, (pipeline, context) =>
            {
                ResilientHttpClientOptions options = Get(context.ServiceProvider, name);
                AddRetry(pipeline, options);
                AddCircuitBreaker(pipeline, options, context.ServiceProvider);

                // Innermost, so each retry gets its own full time (TimeoutRejectedException).
                pipeline.AddTimeout(options.Timeout);
            });

        services.TryAddSingleton<IResilientHttpClientFactory, ResilientHttpClientFactory>();
        return services;
    }

    private static ResilientHttpClientOptions Get(IServiceProvider provider, string name) =>
        provider.GetRequiredService<IOptionsMonitor<ResilientHttpClientOptions>>().Get(name);

    /// <summary>Only GETs, only transient errors, with a growing, jittered wait. Polly needs at least 1 attempt, so 0 is handled in ShouldHandle.</summary>
    private static void AddRetry(ResiliencePipelineBuilder<HttpResponseMessage> pipeline, ResilientHttpClientOptions options) =>
        pipeline.AddRetry(new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = Math.Max(1, options.RetryCount),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            Delay = options.RetryBaseDelay,
            ShouldHandle = args => ValueTask.FromResult(
                options.RetryCount > 0
                && args.Context.GetRequestMessage()?.Method == HttpMethod.Get
                && HttpClientResiliencePredicates.IsTransient(args.Outcome)),
        });

    /// <summary>If too many calls fail, stop calling for a while (BrokenCircuitException) instead of piling onto a service that is down.</summary>
    private static void AddCircuitBreaker(ResiliencePipelineBuilder<HttpResponseMessage> pipeline, ResilientHttpClientOptions options, IServiceProvider provider) =>
        pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
        {
            FailureRatio = options.CircuitBreakerFailureRatio,
            SamplingDuration = options.CircuitBreakerSamplingDuration,
            MinimumThroughput = options.CircuitBreakerMinimumThroughput,
            BreakDuration = options.CircuitBreakerDuration,
            OnOpened = _ =>
            {
                options.OnCircuitStateChanged?.Invoke(provider, true);
                return ValueTask.CompletedTask;
            },
            OnClosed = _ =>
            {
                options.OnCircuitStateChanged?.Invoke(provider, false);
                return ValueTask.CompletedTask;
            },
        });
}
