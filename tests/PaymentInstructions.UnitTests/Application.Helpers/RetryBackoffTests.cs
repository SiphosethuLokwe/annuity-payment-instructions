using PaymentInstructions.Application.Helpers;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Application.Helpers;

/// <summary>
/// Unit tests for <c>RetryBackoff</c>: the wait before the next retry doubles each attempt (10 s, 20 s, 40 s...), is
/// capped at a maximum, and gets a little randomness (jitter) so many failed rows don't all retry at the same second.
/// </summary>
public sealed class RetryBackoffTests
{
    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 20)]
    [InlineData(3, 40)]
    [InlineData(4, 80)]
    public void DelayFor_NoJitter_DoublesFromTheBaseDelay(int attempt, int expectedSeconds)
    {
        RetryBackoff backoff = Create(random: 0);

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), backoff.DelayFor(attempt));
    }

    [Fact]
    public void DelayFor_ManyAttempts_IsCappedAtTheMaximum()
    {
        RetryBackoff backoff = Create(random: 0);

        Assert.Equal(TimeSpan.FromMinutes(15), backoff.DelayFor(20));
    }

    [Fact]
    public void DelayFor_MaximumJitter_AddsAtMostTheJitterFraction()
    {
        RetryBackoff backoff = Create(random: 0.999999);

        TimeSpan delay = backoff.DelayFor(1);

        Assert.InRange(delay.TotalSeconds, 11.99, 12.0);
    }

    /// <summary>
    /// A very high attempt number must still give the capped delay, not an overflow or a negative wait.
    /// </summary>
    [Fact]
    public void DelayFor_HugeAttemptNumber_DoesNotOverflow()
    {
        RetryBackoff backoff = Create(random: 0);

        Assert.Equal(TimeSpan.FromMinutes(15), backoff.DelayFor(int.MaxValue));
    }

    /// <summary>
    /// A backoff whose "random" value is fixed, so the jitter is predictable in the test.
    /// </summary>
    private static RetryBackoff Create(double random) =>
        new(Microsoft.Extensions.Options.Options.Create(new RetryBackoffOptions()), new FixedRandomSource(random));
}
