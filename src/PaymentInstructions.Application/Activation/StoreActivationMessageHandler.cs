using Microsoft.Extensions.Logging;
using PaymentInstructions.Application.Abstractions;
using PaymentInstructions.Domain.Inbox;

namespace PaymentInstructions.Application.Activation;

/// <summary>
/// Called by the Kafka consumer for every message. It only saves; validation happens later in the
/// instruction creator, so this step almost never fails and never blocks the partition.
/// </summary>
public sealed class StoreActivationMessageHandler(
    IInboxRepository inbox,
    TimeProvider timeProvider,
    IPaymentInstructionMetrics metrics,
    ILogger<StoreActivationMessageHandler> logger)
{
    public async Task<StoreActivationResult> HandleAsync(ConsumedMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        Guid? eventId = ActivationJson.TryReadEventId(message.Payload);
        InboxMessage inboxMessage = InboxMessage.Receive(
            eventId,
            message.Topic,
            message.Partition,
            message.Offset,
            message.Payload,
            timeProvider.GetUtcNow().UtcDateTime);

        bool saved = await inbox.TryAddAsync(inboxMessage, cancellationToken);
        if (!saved)
        {
            metrics.RecordInboxReceived(MetricOutcomes.Duplicate);
            logger.LogInformation(
                "Activation {EventId} at {Topic}[{Partition}]@{Offset} was already in the inbox; ignored",
                eventId,
                message.Topic,
                message.Partition,
                message.Offset);
            return StoreActivationResult.Duplicate;
        }

        metrics.RecordInboxReceived(MetricOutcomes.Saved);
        logger.LogInformation(
            "Activation {EventId} at {Topic}[{Partition}]@{Offset} saved to the inbox as {InboxMessageId}",
            eventId,
            message.Topic,
            message.Partition,
            message.Offset,
            inboxMessage.Id);
        return StoreActivationResult.Saved;
    }
}
