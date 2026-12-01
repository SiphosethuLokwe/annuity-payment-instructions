using PaymentInstructions.Domain.Interfaces;

namespace PaymentInstructions.Application.Helpers;

/// <summary>
/// The real random numbers behind <c>IRandomSource</c>, used for retry jitter. Behind an interface so tests can use
/// a fixed number and get exact, repeatable delays.
/// </summary>
public sealed class SystemRandomSource : IRandomSource
{
    /// <summary>A random number from 0 (inclusive) to 1 (exclusive).</summary>
    public double NextDouble() => Random.Shared.NextDouble();
}
