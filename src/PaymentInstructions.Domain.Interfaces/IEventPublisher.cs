using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.Domain.Interfaces;

/// <summary>Sends one outbox event to Kafka.</summary>
/// <remarks>
/// Used by <c>PublishOutboxHandler</c>; implemented by <c>KafkaEventPublisher</c>. The handler only marks the outbox
/// row as published after this returns, so an event is never marked sent when Kafka didn't get it.
/// </remarks>
public interface IEventPublisher
{
    /// <summary>Returns once the broker has acknowledged the message; throws if it did not.</summary>
    Task PublishAsync(OutboxEnvelope envelope, CancellationToken cancellationToken);
}
