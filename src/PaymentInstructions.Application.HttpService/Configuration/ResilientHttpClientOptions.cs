namespace PaymentInstructions.Application.HttpService.Configuration;

/// <summary>
/// How one named client is called: where, how long to wait per attempt, how often to retry a read, and when the
/// circuit breaker opens.
/// </summary>
/// <remarks>
/// Filled in by each client's <c>ServiceCollectionExtensions</c> from its own bound configuration (for example
/// <c>PaymentServiceOptions</c>), the same way TFG maps <c>ResilientHttpClientConfiguration</c>.
/// </remarks>
public sealed class ResilientHttpClientOptions
{
    /// <summary>Null when the client always sends absolute URLs (the token endpoint).</summary>
    public Uri? BaseAddress { get; set; }

    /// <summary>Per attempt, so each retry gets its full time.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Retries for GET only; 0 switches retry off. Writes are never retried here.</summary>
    public int RetryCount { get; set; }

    /// <summary>The first wait between retries; it doubles each time, with jitter.</summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>The circuit opens when at least this share of calls fail within the sampling window.</summary>
    public double CircuitBreakerFailureRatio { get; set; } = 0.5;

    public TimeSpan CircuitBreakerSamplingDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The circuit can't open on fewer calls than this in the window.</summary>
    public int CircuitBreakerMinimumThroughput { get; set; } = 10;

    /// <summary>How long calls are refused locally before a trial call is let through.</summary>
    public TimeSpan CircuitBreakerDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Called with true when the circuit opens and false when it closes, for example to set a gauge.</summary>
    public Action<IServiceProvider, bool>? OnCircuitStateChanged { get; set; }
}
