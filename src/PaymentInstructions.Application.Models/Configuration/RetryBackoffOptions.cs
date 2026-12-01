using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>
/// The wait between retries of a row (<c>RetryBackoff</c> section): 10 s, 20 s, 40 s... doubling up to a maximum,
/// with some randomness. The result is written to <c>NextAttemptAtUtc</c>.
/// </summary>
/// <remarks>Read by <c>RetryBackoff</c> (Application.Helpers), which the handlers use to schedule the next attempt.</remarks>
public sealed record RetryBackoffOptions
{
    public const string SectionName = "RetryBackoff";

    /// <summary>The first wait. Each later attempt doubles it.</summary>
    public TimeSpan BaseDelay { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>The longest wait, however many attempts there have been.</summary>
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Up to this fraction of the delay is added at random, so retries don't all arrive together.</summary>
    [Range(0.0, 1.0)]
    public double JitterFraction { get; init; } = 0.2;
}
