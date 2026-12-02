using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Interfaces;

namespace PaymentInstructions.Application.Helpers;

/// <summary>min(base x 2^(attempt-1), max) plus up to JitterFraction of that delay at random: 10 s, 20 s, 40 s ... 15 min.</summary>
/// <remarks>
/// Used for every retry wait: eligibility retries (inbox job), temporary submission failures (submit job) and status
/// checks (submit and reconcile jobs). Growing waits give a struggling service room to recover; the random extra
/// (jitter) stops many instructions that failed together from all retrying at the same second.
/// </remarks>
public sealed class RetryBackoff(IOptions<RetryBackoffOptions> options, IRandomSource random)
{
    private readonly RetryBackoffOptions _options = options.Value;

    /// <summary>
    /// How long to wait before attempt number <paramref name="attempt"/> (1 = first retry). The attempt is clamped
    /// to 1..30 so 2^n can't overflow; the result never exceeds MaxDelay plus its jitter.
    /// </summary>
    public TimeSpan DelayFor(int attempt)
    {
        int exponent = Math.Clamp(attempt, 1, 30) - 1;
        double baseSeconds = _options.BaseDelay.TotalSeconds * Math.Pow(2, exponent);
        double cappedSeconds = Math.Min(baseSeconds, _options.MaxDelay.TotalSeconds);
        double jitterSeconds = cappedSeconds * _options.JitterFraction * random.NextDouble();
        return TimeSpan.FromSeconds(cappedSeconds + jitterSeconds);
    }
}
