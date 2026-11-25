using PaymentInstructions.Application.Abstractions;

namespace PaymentInstructions.Application.Tests.Fakes;

internal sealed class FixedRandomSource(double value = 0) : IRandomSource
{
    public double NextDouble() => value;
}
