using Microsoft.EntityFrameworkCore.Storage;
using PaymentInstructions.Domain.UnitOfWork;
using PaymentInstructions.Infrastructure.Persistence.Context;

namespace PaymentInstructions.Infrastructure.Persistence.UnitOfWork;

/// <summary>
/// The handlers' way to save and to run work in a transaction, without depending on EF Core. Wraps the one
/// <c>PaymentInstructionsDbContext</c> of the current scope.
/// </summary>
internal sealed class PaymentInstructionsUnitOfWork(PaymentInstructionsDbContext db) : IPaymentInstructionsUnitOfWork
{
    /// <summary>Saves every pending change in one transaction, with audit rows and events added (see <c>PaymentInstructionsDbContext.SaveChangesAsync</c>).</summary>
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> inside one database transaction and commits if it finishes. If it throws, the
    /// transaction is rolled back when it is disposed.
    /// </summary>
    /// <remarks>
    /// Used where locks must last across several statements: the claims (lock rows, defer them, save) in the inbox,
    /// submit and reconcile jobs, and the outbox publisher (the <c>sp_getapplock</c> lock is held until this commits).
    /// </remarks>
    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);

        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        T result = await work(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    /// <summary>Forgets every unsaved change and every loaded entity in this scope.</summary>
    /// <remarks>
    /// Called by the handlers after a failed save (a concurrency conflict or a database error), so the half-done
    /// changes aren't saved by accident with the next item in the batch.
    /// </remarks>
    public void DiscardChanges() => db.ChangeTracker.Clear();
}
