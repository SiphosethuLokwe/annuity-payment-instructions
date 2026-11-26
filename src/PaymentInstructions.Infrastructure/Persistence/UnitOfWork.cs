using Microsoft.EntityFrameworkCore.Storage;
using PaymentInstructions.Application.Abstractions;

namespace PaymentInstructions.Infrastructure.Persistence;

internal sealed class UnitOfWork(PaymentInstructionsDbContext db) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);

        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        T result = await work(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public void DiscardChanges() => db.ChangeTracker.Clear();
}
