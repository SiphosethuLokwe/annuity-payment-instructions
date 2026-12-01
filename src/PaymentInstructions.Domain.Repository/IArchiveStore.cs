namespace PaymentInstructions.Domain.Repository;

/// <summary>
/// Moves finished rows out of the live tables into the <c>archive</c> schema, in small batches.
/// </summary>
/// <remarks>
/// Used by <c>ArchiveFinishedMessagesHandler</c>, run daily by <c>ArchiveWorker</c>. Keeps the live tables small so
/// the jobs' queries stay fast, while keeping the history for investigations. Small batches keep each transaction
/// and its locks short, so the other jobs aren't blocked.
/// </remarks>
public interface IArchiveStore
{
    /// <summary>Moves one batch of Processed inbox rows older than the cut-off. Returns how many moved.</summary>
    Task<int> ArchiveInboxBatchAsync(DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken);

    /// <summary>Moves one batch of rejected messages older than the cut-off. Returns how many moved.</summary>
    Task<int> ArchiveRejectedBatchAsync(DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken);

    /// <summary>Moves one batch of published outbox rows older than the cut-off. Returns how many moved.</summary>
    Task<int> ArchiveOutboxBatchAsync(DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken);
}
