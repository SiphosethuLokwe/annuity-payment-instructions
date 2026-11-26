using PaymentInstructions.Domain.Repository;

namespace PaymentInstructions.UnitTests.Fakes;

internal sealed class SequenceReferenceGenerator : IReferenceGenerator
{
    private int _next = 12345;

    public Task<string> NextAsync(CancellationToken cancellationToken) => Task.FromResult($"P-{_next++}");
}
