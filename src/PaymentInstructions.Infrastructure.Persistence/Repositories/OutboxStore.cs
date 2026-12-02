using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Sql;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

/// <summary>
/// Reads and updates the outbox for the publisher (<c>PublishOutboxHandler</c>). The rows themselves are written by
/// <c>PaymentInstructionsDbContext</c> when a change is saved.
/// </summary>
internal sealed class OutboxStore(PaymentInstructionsDbContext db) : IOutboxStore
{
    /// <summary>
    /// Tries to become the only publisher right now, using SQL Server's <c>sp_getapplock</c>. True if it got the
    /// lock; false at once (no waiting) if another copy of the service holds it.
    /// </summary>
    /// <remarks>
    /// Must be called inside a transaction (<c>PublishOutboxHandler</c> uses <c>ExecuteInTransactionAsync</c>): the
    /// lock belongs to the transaction and is released when it commits, or when the connection dies. One publisher
    /// at a time keeps events in order. See <c>OutboxSql</c>.
    /// </remarks>
    public async Task<bool> TryTakePublisherLockAsync(CancellationToken cancellationToken)
    {
        SqlParameter result = new("@result", SqlDbType.Int) { Direction = ParameterDirection.Output };
        SqlParameter resource = new("@resource", SqlDbType.NVarChar, 255) { Value = OutboxSql.PublisherLockResource };
        await db.Database.ExecuteSqlRawAsync(OutboxSql.TakePublisherLock, [result, resource], cancellationToken);
        return result.Value is int code && code >= 0;
    }

    /// <summary>The next <paramref name="batchSize"/> unsent events, oldest (lowest Id) first. Read-only, not tracked.</summary>
    public async Task<IReadOnlyList<OutboxEnvelope>> ReadUnpublishedAsync(int batchSize, CancellationToken cancellationToken) =>
        await db.OutboxMessages
            .AsNoTracking()
            .Where(m => m.PublishedAtUtc == null)
            .OrderBy(m => m.Id)
            .Take(batchSize)
            .Select(m => new OutboxEnvelope
            {
                Id = m.Id,
                EventId = m.EventId,
                Topic = m.Topic,
                MessageKey = m.MessageKey,
                EventType = m.EventType,
                Payload = m.Payload,
                CreatedAtUtc = m.CreatedAtUtc,
                TraceParent = m.TraceParent,
            })
            .ToListAsync(cancellationToken);

    /// <summary>Marks one event as sent (sets <c>PublishedAtUtc</c>, clears the last error), straight in the database.</summary>
    /// <remarks>
    /// Called after Kafka confirmed the event. If the service crashes between Kafka's confirmation and this update,
    /// the event is sent again next time: at-least-once, which is why consumers ignore an <c>eventId</c> they've seen.
    /// </remarks>
    public Task MarkPublishedAsync(long id, DateTime publishedAtUtc, CancellationToken cancellationToken) =>
        db.OutboxMessages
            .Where(m => m.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.PublishedAtUtc, publishedAtUtc).SetProperty(m => m.LastError, (string?)null), cancellationToken);

    /// <summary>Adds 1 to the publish attempts and stores the error, so a stuck event is visible in SSMS.</summary>
    /// <remarks>The publisher then stops this run, so no later event overtakes the one that failed.</remarks>
    public Task RecordPublishFailureAsync(long id, string error, CancellationToken cancellationToken) =>
        db.OutboxMessages
            .Where(m => m.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.PublishAttempts, m => m.PublishAttempts + 1).SetProperty(m => m.LastError, error), cancellationToken);

    /// <summary>When the oldest unsent event was created, or null if everything is sent.</summary>
    /// <remarks>Feeds the "oldest unpublished age" metric: if it keeps growing, publishing is stuck.</remarks>
    public Task<DateTime?> GetOldestUnpublishedCreatedAtAsync(CancellationToken cancellationToken) =>
        db.OutboxMessages
            .Where(m => m.PublishedAtUtc == null)
            .OrderBy(m => m.Id)
            .Select(m => (DateTime?)m.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
}
