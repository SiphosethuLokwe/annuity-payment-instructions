using PaymentInstructions.Application.Abstractions;

namespace PaymentInstructions.Infrastructure.Observability;

internal sealed class SystemRandomSource : IRandomSource
{
    public double NextDouble() => Random.Shared.NextDouble();
}
