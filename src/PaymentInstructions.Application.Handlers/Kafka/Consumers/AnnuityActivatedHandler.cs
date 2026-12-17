using Microsoft.Extensions.Logging;
using PaymentInstructions.Application.Events.Models;
using PaymentInstructions.Application.Handlers.Models;
using PaymentInstructions.Application.Helpers;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.UnitOfWork;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;

namespace PaymentInstructions.Application.Handlers.Kafka.Consumers;

/// <summary>
/// Called by the Kafka consumer for every message. It only saves; validation happens later in the
/// instruction creator, so this step almost never fails and never blocks the partition.
/// </summary>
/// <remarks>
/// Job 1, the inbox. The caller (<c>ActivationConsumerWorker</c>) stores the Kafka offset only after this returns,
/// so a crash before the save means Kafka delivers the message again; it is never lost.
/// </remarks>
public sealed class AnnuityActivatedHandler(
    IUnitOfWorkFactory<IPaymentInstructionsUnitOfWork> unitOfWorkFactory,
    TimeProvider timeProvider,
    IPaymentInstructionMetrics metrics,
    ILogger<AnnuityActivatedHandler> logger)
{
    /// <summary>
    /// Saves the message to the inbox as Received, or recognises it as already received and does nothing.
    /// </summary>
    /// <remarks>
    /// Returns <see cref="StoreActivationResult.Duplicate"/> for a redelivery; that is normal, not an error, and the
    /// offset is still stored. Any other failure (database down) throws, and the consumer retries the same message.
    /// </remarks>
    public async Task<StoreActivationResult> SaveToInboxAsync(ConsumedMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        using IPaymentInstructionsUnitOfWork unitOfWork = unitOfWorkFactory.Create();

        Guid? eventId = ActivationJson.TryReadEventId(message.Payload);
        InboxMessage inboxMessage = InboxMessage.Receive(
            eventId,
            message.Topic,
            message.Partition,
            message.Offset,
            message.Payload,
            timeProvider.GetUtcNow().UtcDateTime,
            message.TraceParent);

        if (!await TrySaveAsync(unitOfWork, inboxMessage, cancellationToken))
        {
            metrics.RecordInboxReceived(MetricOutcomes.Duplicate);
            logger.LogInformation(
                "Activation {EventId} at {Topic}[{Partition}]@{Offset} was already received; ignored",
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

    /// <summary>
    /// False when the message was already received: rejected and moved out of the inbox (checked here), or still
    /// in the inbox (its unique indexes refuse the save).
    /// </summary>
    private async Task<bool> TrySaveAsync(IPaymentInstructionsUnitOfWork unitOfWork, InboxMessage inboxMessage, CancellationToken cancellationToken)
    {
        // A rejected message has left the inbox, so the inbox's unique indexes can't catch its redelivery: check here.
        if (await unitOfWork.InboxRepository.IsAlreadyRejectedAsync(inboxMessage, cancellationToken))
        {
            return false;
        }

        unitOfWork.InboxRepository.Add(inboxMessage);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DuplicateKeyException)
        {
            // Same eventId or same topic/partition/offset already in the inbox. Forget the failed insert so the
            // DbContext doesn't try it again.
            unitOfWork.DiscardChanges();
            return false;
        }
    }
}
