using PaymentInstructions.Domain.Interfaces;

namespace PaymentInstructions.UnitTests.Fakes;

internal sealed class FixedRandomSource(double value = 0) : IRandomSource
{
    public double NextDouble() => value;
}
