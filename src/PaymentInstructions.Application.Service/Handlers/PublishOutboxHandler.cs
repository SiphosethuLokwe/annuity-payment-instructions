using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.UnitOfWork;

namespace PaymentInstructions.Application.Service.Handlers;

/// <summary>
/// Publishes unsent outbox rows oldest first and marks each one once Kafka confirms. On the first failure it
/// stops, so later events never overtake an earlier one. Only one replica publishes at a time: the batch runs
/// in a transaction that holds the publisher lock, and a replica that cannot take it skips the tick. Delivery
/// is at least once (a crash after Kafka confirms but before the commit resends the batch); consumers
/// de-duplicate on eventId and order by statusVersion.
/// </summary>
/// <remarks>
/// Job 5, run every second by <c>OutboxPublisherWorker</c>. The outbox exists because the database and Kafka can't
/// share one transaction: the event is saved with the change, and this job sends it afterwards.
/// </remarks>
public sealed class PublishOutboxHandler(
    IEventPublisher publisher,
    IUnitOfWorkFactory<IPaymentInstructionsUnitOfWork> unitOfWorkFactory,
    IOptions<ProcessingOptions> options,
    TimeProvider timeProvider,
    IPaymentInstructionMetrics metrics,
    ILogger<PublishOutboxHandler> logger)
{
    private const int LastErrorMaxLength = 500;

    /// <summary>
    /// One run: publishes what it can, then updates the "oldest unpublished event" age metric (an alert fires if
    /// events are stuck). Returns how many were published.
    /// </summary>
    public async Task<int> PublishUnsentEventsAsync(CancellationToken cancellationToken)
    {
        using IPaymentInstructionsUnitOfWork unitOfWork = unitOfWorkFactory.Create();
        int published = await unitOfWork.ExecuteInTransactionAsync(ct => PublishWhileHoldingTheLockAsync(unitOfWork, ct), cancellationToken);

        DateTime? oldest = await unitOfWork.OutboxStore.GetOldestUnpublishedCreatedAtAsync(cancellationToken);
        double ageSeconds = oldest is { } createdAt ? Math.Max(0, (timeProvider.GetUtcNow().UtcDateTime - createdAt).TotalSeconds) : 0;
        metrics.SetOutboxOldestUnpublishedAge(ageSeconds);

        return published;
    }

    /// <summary>
    /// Inside the transaction: take the publisher lock (<c>sp_getapplock</c>) or skip, read the oldest unsent rows,
    /// send them in order, mark each published once Kafka confirms. Stops at the first failure.
    /// </summary>
    /// <remarks>
    /// The lock is released when the transaction ends. Rows sent before a failure are still committed as published.
    /// </remarks>
    private async Task<int> PublishWhileHoldingTheLockAsync(IPaymentInstructionsUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        if (!await unitOfWork.OutboxStore.TryTakePublisherLockAsync(cancellationToken))
        {
            logger.LogDebug("Another replica holds the outbox publisher lock; skipping this run");
            return 0;
        }

        IReadOnlyList<OutboxEnvelope> pending = await unitOfWork.OutboxStore.ReadUnpublishedAsync(options.Value.BatchSize, cancellationToken);

        int published = 0;
        foreach (OutboxEnvelope envelope in pending)
        {
            try
            {
                await publisher.PublishAsync(envelope, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                metrics.RecordOutboxPublishFailure();
                logger.LogError(ex, "Could not publish outbox message {OutboxMessageId} ({EventType}) to {Topic}; will retry in order", envelope.Id, envelope.EventType, envelope.Topic);
                string error = ex.Message.Length > LastErrorMaxLength ? ex.Message[..LastErrorMaxLength] : ex.Message;
                await unitOfWork.OutboxStore.RecordPublishFailureAsync(envelope.Id, error, cancellationToken);

                // Stop here: sending later events now would let them overtake this one.
                break;
            }

            await unitOfWork.OutboxStore.MarkPublishedAsync(envelope.Id, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
            metrics.RecordOutboxPublished();
            published++;
            logger.LogDebug("Published outbox message {OutboxMessageId} ({EventType}) to {Topic}", envelope.Id, envelope.EventType, envelope.Topic);
        }

        return published;
    }
}
