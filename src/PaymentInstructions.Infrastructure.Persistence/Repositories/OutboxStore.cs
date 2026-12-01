using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Infrastructure.Persistence.Context;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

internal sealed class OutboxStore(PaymentInstructionsDbContext db) : IOutboxStore
{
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

    public Task MarkPublishedAsync(long id, DateTime publishedAtUtc, CancellationToken cancellationToken) =>
        db.OutboxMessages
            .Where(m => m.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.PublishedAtUtc, publishedAtUtc).SetProperty(m => m.LastError, (string?)null), cancellationToken);

    public Task RecordPublishFailureAsync(long id, string error, CancellationToken cancellationToken) =>
        db.OutboxMessages
            .Where(m => m.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.PublishAttempts, m => m.PublishAttempts + 1).SetProperty(m => m.LastError, error), cancellationToken);

    public Task<DateTime?> GetOldestUnpublishedCreatedAtAsync(CancellationToken cancellationToken) =>
        db.OutboxMessages
            .Where(m => m.PublishedAtUtc == null)
            .OrderBy(m => m.Id)
            .Select(m => (DateTime?)m.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
}
