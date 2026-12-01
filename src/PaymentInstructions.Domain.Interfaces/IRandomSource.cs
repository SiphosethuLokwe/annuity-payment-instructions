namespace PaymentInstructions.Domain.Interfaces;

/// <summary>A source of random numbers, used to add "jitter" (a random extra wait) to retry delays.</summary>
/// <remarks>
/// Used by <c>RetryBackoff</c>; the real one is <c>SystemRandomSource</c>. Jitter stops many failed instructions
/// retrying at exactly the same moment and hitting the Payment Service all at once. It is an interface so tests can
/// supply a fixed number and get predictable delays.
/// </remarks>
public interface IRandomSource
{
    /// <summary>A value in [0, 1).</summary>
    double NextDouble();
}
