namespace PaymentInstructions.Domain.Repository;

public interface IArchiveStore
{
    /// <summary>Moves one batch of Processed inbox rows older than the cut-off. Returns how many moved.</summary>
    Task<int> ArchiveInboxBatchAsync(DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken);

    /// <summary>Moves one batch of rejected messages older than the cut-off. Returns how many moved.</summary>
    Task<int> ArchiveRejectedBatchAsync(DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken);

    /// <summary>Moves one batch of published outbox rows older than the cut-off. Returns how many moved.</summary>
    Task<int> ArchiveOutboxBatchAsync(DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken);
}
