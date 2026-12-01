using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.Domain.Repository;

/// <summary>Reads and updates the outbox table for the outbox publisher (<c>PublishOutboxHandler</c>).</summary>
/// <remarks>Implemented by <c>OutboxStore</c>.</remarks>
public interface IOutboxStore
{
    /// <summary>
    /// Takes the single-publisher lock for the current transaction. False means another replica is publishing;
    /// the caller must not publish, or events for one instruction could overtake each other.
    /// </summary>
    Task<bool> TryTakePublisherLockAsync(CancellationToken cancellationToken);

    /// <summary>Oldest first, so the events for one instruction are published in the order they happened.</summary>
    Task<IReadOnlyList<OutboxEnvelope>> ReadUnpublishedAsync(int batchSize, CancellationToken cancellationToken);

    /// <summary>
    /// Sets <c>PublishedAtUtc</c> and clears the last error, so the row is not sent again. Called only after Kafka
    /// has confirmed the event.
    /// </summary>
    Task MarkPublishedAsync(long id, DateTime publishedAtUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Adds 1 to <c>PublishAttempts</c> and stores the error. The row stays unpublished and is tried again on the next
    /// run, still in order.
    /// </summary>
    Task RecordPublishFailureAsync(long id, string error, CancellationToken cancellationToken);

    /// <summary>
    /// When the oldest unsent event was created, or null if everything is sent. Used for the
    /// <c>outbox_oldest_unpublished_age_seconds</c> metric.
    /// </summary>
    Task<DateTime?> GetOldestUnpublishedCreatedAtAsync(CancellationToken cancellationToken);
}
