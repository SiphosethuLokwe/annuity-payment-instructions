using PaymentInstructions.Domain.Interfaces;

namespace PaymentInstructions.Application.Helpers;

public sealed class SystemRandomSource : IRandomSource
{
    public double NextDouble() => Random.Shared.NextDouble();
}
