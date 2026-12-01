using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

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

    public TimeSpan StatusRetryBaseDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    [Range(0.01, 1.0)]
    public double CircuitFailureRatio { get; init; } = 0.5;

    public TimeSpan CircuitSamplingDuration { get; init; } = TimeSpan.FromSeconds(30);

    [Range(2, 1000)]
    public int CircuitMinimumThroughput { get; init; } = 10;

    public TimeSpan CircuitBreakDuration { get; init; } = TimeSpan.FromSeconds(30);
}
