using Microsoft.Extensions.Logging;
using PaymentInstructions.Application.Events.Models;
using PaymentInstructions.Application.Handlers.Models;
using PaymentInstructions.Application.Helpers;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.Repository;

namespace PaymentInstructions.Application.Handlers.Kafka.Consumers;

/// <summary>
/// Called by the Kafka consumer for every message. It only saves; validation happens later in the
/// instruction creator, so this step almost never fails and never blocks the partition.
/// </summary>
public sealed class AnnuityActivatedHandler(
    IInboxRepository inbox,
    TimeProvider timeProvider,
    IPaymentInstructionMetrics metrics,
    ILogger<AnnuityActivatedHandler> logger)
{
    public async Task<StoreActivationResult> SaveToInboxAsync(ConsumedMessage message, CancellationToken cancellationToken)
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
