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
}
