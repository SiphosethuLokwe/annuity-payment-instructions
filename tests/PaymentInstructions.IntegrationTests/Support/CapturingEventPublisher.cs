using System.Collections.Concurrent;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.IntegrationTests.Support;

internal sealed class CapturingEventPublisher : IEventPublisher
{
    public ConcurrentQueue<OutboxEnvelope> Published { get; } = new();

    public Task PublishAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
    {
        Published.Enqueue(envelope);
        return Task.CompletedTask;
    }
}
