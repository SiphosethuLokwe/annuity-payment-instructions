using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

public sealed record RetryBackoffOptions
{
    public const string SectionName = "RetryBackoff";

    public TimeSpan BaseDelay { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Up to this fraction of the delay is added at random, so retries don't all arrive together.</summary>
    [Range(0.0, 1.0)]
    public double JitterFraction { get; init; } = 0.2;
}
