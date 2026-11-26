using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.Domain.Repository;

public interface IOutboxStore
{
    /// <summary>Oldest first, so the events for one instruction are published in the order they happened.</summary>
    Task<IReadOnlyList<OutboxEnvelope>> ReadUnpublishedAsync(int batchSize, CancellationToken cancellationToken);

    Task MarkPublishedAsync(long id, DateTime publishedAtUtc, CancellationToken cancellationToken);

    Task RecordPublishFailureAsync(long id, string error, CancellationToken cancellationToken);

    Task<DateTime?> GetOldestUnpublishedCreatedAtAsync(CancellationToken cancellationToken);
}
