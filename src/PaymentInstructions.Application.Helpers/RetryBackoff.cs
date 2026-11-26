using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Interfaces;

namespace PaymentInstructions.Application.Helpers;

/// <summary>min(base x 2^(attempt-1), max) plus up to JitterFraction of that delay at random: 10 s, 20 s, 40 s ... 15 min.</summary>
public sealed class RetryBackoff(IOptions<RetryBackoffOptions> options, IRandomSource random)
{
    private readonly RetryBackoffOptions _options = options.Value;

    public TimeSpan DelayFor(int attempt)
    {
        int exponent = Math.Clamp(attempt, 1, 30) - 1;
        double baseSeconds = _options.BaseDelay.TotalSeconds * Math.Pow(2, exponent);
        double cappedSeconds = Math.Min(baseSeconds, _options.MaxDelay.TotalSeconds);
        double jitterSeconds = cappedSeconds * _options.JitterFraction * random.NextDouble();
        return TimeSpan.FromSeconds(cappedSeconds + jitterSeconds);
    }
}
