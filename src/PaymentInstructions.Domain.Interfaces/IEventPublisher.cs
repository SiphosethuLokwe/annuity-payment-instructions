using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.Domain.Interfaces;

public interface IEventPublisher
{
    /// <summary>Returns once the broker has acknowledged the message; throws if it did not.</summary>
    Task PublishAsync(OutboxEnvelope envelope, CancellationToken cancellationToken);
}
