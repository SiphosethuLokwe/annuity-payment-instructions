using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Sql;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

internal sealed class InboxRepository(PaymentInstructionsDbContext db) : IInboxRepository
{
    public void Add(InboxMessage message) => db.InboxMessages.Add(message);

    public async Task<IReadOnlyList<InboxMessage>> LockDueAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        await db.InboxMessages
            .FromSqlRaw(
                InstructionSql.LockDueInbox,
                new SqlParameter("@batchSize", System.Data.SqlDbType.Int) { Value = batchSize },
                new SqlParameter("@nowUtc", System.Data.SqlDbType.DateTime2) { Value = nowUtc })
            .ToListAsync(cancellationToken);

    public Task<InboxMessage?> GetAsync(long id, CancellationToken cancellationToken) =>
        db.InboxMessages.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public Task<bool> IsAlreadyRejectedAsync(InboxMessage message, CancellationToken cancellationToken) =>
        message.EventId is { } eventId
            ? db.RejectedInboxMessages.AnyAsync(r => r.EventId == eventId, cancellationToken)
            : db.RejectedInboxMessages.AnyAsync(r => r.Topic == message.Topic && r.Partition == message.Partition && r.Offset == message.Offset, cancellationToken);

    public void MoveToRejected(InboxMessage message, RejectedInboxMessage rejected)
    {
        db.RejectedInboxMessages.Add(rejected);
        db.InboxMessages.Remove(message);
    }

    public void RemoveDuplicate(InboxMessage message) => db.InboxMessages.Remove(message);
}
