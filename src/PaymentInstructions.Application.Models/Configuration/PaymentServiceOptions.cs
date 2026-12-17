using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>
/// Where the Payment Service is and how hard to try when calling it (<c>PaymentService</c> section): timeout,
/// status-check retries and circuit breaker.
/// </summary>
/// <remarks>Mapped onto the resilient client by <c>AddPaymentClient</c> (Thirdparty.PaymentApi <c>ServiceCollectionExtensions</c>).</remarks>
public sealed record PaymentServiceOptions
{
    public const string SectionName = "PaymentService";

    [Required]
    public required Uri BaseAddress { get; init; }

    /// <summary>Per attempt. Shorter than the submission lease (renewed before each call), so only a crash lets the lease expire.</summary>
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Retries for GET status only. POST is never retried in process.</summary>
    [Range(0, 5)]
    public int StatusRetries { get; init; } = 2;

    /// <summary>The first wait between status-check retries; it doubles each time, with some randomness.</summary>
    public TimeSpan StatusRetryBaseDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>The circuit opens when at least this share of calls fail (0.5 = half) within the sampling window.</summary>
    [Range(0.01, 1.0)]
    public double CircuitFailureRatio { get; init; } = 0.5;

    /// <summary>The window over which the failure share is measured.</summary>
    public TimeSpan CircuitSamplingDuration { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>The circuit can't open on fewer calls than this in the window, so two unlucky calls don't trip it.</summary>
    [Range(2, 1000)]
    public int CircuitMinimumThroughput { get; init; } = 10;

    /// <summary>How long the circuit stays open (calls refused locally) before a trial call is let through.</summary>
    public TimeSpan CircuitBreakDuration { get; init; } = TimeSpan.FromSeconds(30);
}
