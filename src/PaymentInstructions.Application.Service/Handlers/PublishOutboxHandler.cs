using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.Repository;

namespace PaymentInstructions.Application.Service.Handlers;

/// <summary>
/// Publishes unsent outbox rows oldest first and marks each one once Kafka confirms. On the first failure it
/// stops, so later events never overtake an earlier one. Delivery is at least once; consumers de-duplicate.
/// </summary>
public sealed class PublishOutboxHandler(
    IOutboxStore store,
    IEventPublisher publisher,
    IOptions<ProcessingOptions> options,
    TimeProvider timeProvider,
    IPaymentInstructionMetrics metrics,
    ILogger<PublishOutboxHandler> logger)
{
    private const int LastErrorMaxLength = 500;

    public async Task<int> PublishUnsentEventsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<OutboxEnvelope> pending = await store.ReadUnpublishedAsync(options.Value.BatchSize, cancellationToken);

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
                await store.RecordPublishFailureAsync(envelope.Id, error, cancellationToken);
                break;
            }

            await store.MarkPublishedAsync(envelope.Id, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
            metrics.RecordOutboxPublished();
            published++;
            logger.LogDebug("Published outbox message {OutboxMessageId} ({EventType}) to {Topic}", envelope.Id, envelope.EventType, envelope.Topic);
        }

        DateTime? oldest = await store.GetOldestUnpublishedCreatedAtAsync(cancellationToken);
        double ageSeconds = oldest is { } createdAt ? Math.Max(0, (timeProvider.GetUtcNow().UtcDateTime - createdAt).TotalSeconds) : 0;
        metrics.SetOutboxOldestUnpublishedAge(ageSeconds);

        return published;
    }
}
