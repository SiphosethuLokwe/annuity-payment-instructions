using System.Collections.Concurrent;
using PaymentInstructions.Application.Abstractions;

namespace PaymentInstructions.Host.Tests.Support;

internal sealed class CapturingEventPublisher : IEventPublisher
{
    public ConcurrentQueue<OutboxEnvelope> Published { get; } = new();

    public Task PublishAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
    {
        Published.Enqueue(envelope);
        return Task.CompletedTask;
    }
}
