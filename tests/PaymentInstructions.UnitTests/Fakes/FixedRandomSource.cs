using PaymentInstructions.Domain.Interfaces;

namespace PaymentInstructions.UnitTests.Fakes;

/// <summary>
/// A "random" source that always returns the same value, so retry jitter is predictable in tests.
/// </summary>
internal sealed class FixedRandomSource(double value = 0) : IRandomSource
{
    public double NextDouble() => value;
}
