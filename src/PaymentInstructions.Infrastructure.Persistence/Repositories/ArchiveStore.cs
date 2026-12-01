using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Sql;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

/// <summary>
/// Moves finished rows from the working tables to the <c>archive</c> schema, one batch per call, so the working tables
/// stay small and fast. Used by <c>ArchiveFinishedMessagesHandler</c> (the nightly archive job), which calls each
/// method until it returns fewer rows than the batch size, or a maximum number of batches per run.
/// </summary>
internal sealed class ArchiveStore(PaymentInstructionsDbContext db) : IArchiveStore
{
    /// <summary>Moves up to <paramref name="batchSize"/> Processed inbox messages processed before <paramref name="olderThanUtc"/>. Returns how many moved.</summary>
    /// <remarks>Only Processed (2) rows: Received ones are still work, and Failed ones wait for a person.</remarks>
    public Task<int> ArchiveInboxBatchAsync(DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(ArchiveSql.ArchiveInboxBatch, Parameters(olderThanUtc, batchSize), cancellationToken);

    /// <summary>Moves up to <paramref name="batchSize"/> rejected messages rejected before <paramref name="olderThanUtc"/>. Returns how many moved.</summary>
    public Task<int> ArchiveRejectedBatchAsync(DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(ArchiveSql.ArchiveRejectedBatch, Parameters(olderThanUtc, batchSize), cancellationToken);

    /// <summary>Moves up to <paramref name="batchSize"/> outbox events published before <paramref name="olderThanUtc"/>. Unsent events are never moved.</summary>
    public Task<int> ArchiveOutboxBatchAsync(DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(ArchiveSql.ArchiveOutboxBatch, Parameters(olderThanUtc, batchSize), cancellationToken);

    /// <summary>The two typed SQL parameters every archive statement takes.</summary>
    private static SqlParameter[] Parameters(DateTime olderThanUtc, int batchSize) =>
    [
        new("@batchSize", System.Data.SqlDbType.Int) { Value = batchSize },
        new("@olderThanUtc", System.Data.SqlDbType.DateTime2) { Value = olderThanUtc },
    ];
}
