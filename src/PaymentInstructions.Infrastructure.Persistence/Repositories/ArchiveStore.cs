using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Sql;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

internal sealed class ArchiveStore(PaymentInstructionsDbContext db) : IArchiveStore
{
    public Task<int> ArchiveInboxBatchAsync(DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(ArchiveSql.ArchiveInboxBatch, Parameters(olderThanUtc, batchSize), cancellationToken);

    public Task<int> ArchiveRejectedBatchAsync(DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(ArchiveSql.ArchiveRejectedBatch, Parameters(olderThanUtc, batchSize), cancellationToken);

    public Task<int> ArchiveOutboxBatchAsync(DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(ArchiveSql.ArchiveOutboxBatch, Parameters(olderThanUtc, batchSize), cancellationToken);

    private static SqlParameter[] Parameters(DateTime olderThanUtc, int batchSize) =>
    [
        new("@batchSize", System.Data.SqlDbType.Int) { Value = batchSize },
        new("@olderThanUtc", System.Data.SqlDbType.DateTime2) { Value = olderThanUtc },
    ];
}
