using System.Collections.Concurrent;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.IntegrationTests.Support;

/// <summary>
/// Stands in for Kafka: keeps every event the outbox publisher "sends", so a test can check what would have gone out,
/// in what order, without a broker.
/// </summary>
internal sealed class CapturingEventPublisher : IEventPublisher
{
    public ConcurrentQueue<OutboxEnvelope> Published { get; } = new();

    public Task PublishAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
    {
        Published.Enqueue(envelope);
        return Task.CompletedTask;
    }
}
