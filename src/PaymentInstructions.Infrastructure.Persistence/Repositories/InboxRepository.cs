using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;
using PaymentInstructions.Infrastructure.Persistence.Constants;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Sql;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

internal sealed class InboxRepository(PaymentInstructionsDbContext db) : IInboxRepository
{
    public async Task<bool> TryAddAsync(InboxMessage message, CancellationToken cancellationToken)
    {
        // A rejected message has left the inbox, so its unique indexes no longer see it: check its table too.
        if (await IsAlreadyRejectedAsync(message, cancellationToken))
        {
            return false;
        }

        db.InboxMessages.Add(message);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (ConcurrencyConflictException ex) when (SqlErrors.IsUniqueViolation(ex))
        {
            db.Entry(message).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<IReadOnlyList<long>> ClaimDueAsync(int batchSize, DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        List<InboxMessage> due = await db.InboxMessages
            .FromSqlRaw(
                InstructionSql.LockDueInbox,
                new SqlParameter("@batchSize", System.Data.SqlDbType.Int) { Value = batchSize },
                new SqlParameter("@nowUtc", System.Data.SqlDbType.DateTime2) { Value = nowUtc })
            .ToListAsync(cancellationToken);

        foreach (InboxMessage message in due)
        {
            message.Defer(claimedUntilUtc);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return [.. due.Select(m => m.Id)];
    }

    public Task<InboxMessage?> GetAsync(long id, CancellationToken cancellationToken) =>
        db.InboxMessages.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public Task<bool> IsAlreadyRejectedAsync(InboxMessage message, CancellationToken cancellationToken) =>
        message.EventId is { } eventId
            ? db.RejectedInboxMessages.AnyAsync(r => r.EventId == eventId, cancellationToken)
            : db.RejectedInboxMessages.AnyAsync(r => r.Topic == message.Topic && r.Partition == message.Partition && r.Offset == message.Offset, cancellationToken);

    public void MoveToRejected(InboxMessage message)
    {
        db.RejectedInboxMessages.Add(RejectedInboxMessage.From(message));
        db.InboxMessages.Remove(message);
    }

    public void RemoveDuplicate(InboxMessage message) => db.InboxMessages.Remove(message);
}
