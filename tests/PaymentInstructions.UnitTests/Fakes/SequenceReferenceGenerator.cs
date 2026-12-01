using PaymentInstructions.Domain.Repository;

namespace PaymentInstructions.UnitTests.Fakes;

/// <summary>
/// Hands out P-12345, P-12346... in memory, like the SQL Server sequence does in production.
/// </summary>
internal sealed class SequenceReferenceGenerator : IReferenceGenerator
{
    private int _next = 12345;

    public Task<string> NextAsync(CancellationToken cancellationToken) => Task.FromResult($"P-{_next++}");
}
