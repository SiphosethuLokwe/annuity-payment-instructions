using Microsoft.EntityFrameworkCore.Storage;
using PaymentInstructions.Domain.UnitOfWork;
using PaymentInstructions.Infrastructure.Persistence.Context;

namespace PaymentInstructions.Infrastructure.Persistence.UnitOfWork;

internal sealed class PaymentInstructionsUnitOfWork(PaymentInstructionsDbContext db) : IPaymentInstructionsUnitOfWork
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
