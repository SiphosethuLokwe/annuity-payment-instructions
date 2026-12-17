using Microsoft.EntityFrameworkCore.Storage;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Domain.UnitOfWork;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Repositories;

namespace PaymentInstructions.Infrastructure.Persistence.UnitOfWork;

/// <summary>
/// One DbContext and the repositories over it. Created by <see cref="PaymentInstructionsUnitOfWorkFactory"/>; disposing
/// it disposes the DbContext.
/// </summary>
internal sealed class PaymentInstructionsUnitOfWork(PaymentInstructionsDbContext context) : IPaymentInstructionsUnitOfWork
{
    public IInboxRepository InboxRepository { get; } = new InboxRepository(context);

    public IPaymentInstructionRepository PaymentInstructionRepository { get; } = new PaymentInstructionRepository(context);

    public IReferenceGenerator ReferenceGenerator { get; } = new ReferenceGenerator(context);

    public IOutboxStore OutboxStore { get; } = new OutboxStore(context);

    public IArchiveStore ArchiveStore { get; } = new ArchiveStore(context);

    /// <summary>Saves every pending change in one transaction, with audit rows and events added (see <c>PaymentInstructionsDbContext.SaveChangesAsync</c>).</summary>
    public Task SaveChangesAsync(CancellationToken cancellationToken) => context.SaveChangesAsync(cancellationToken);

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

        await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        T result = await work(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    /// <summary>
    /// Forgets every unsaved change, so a failed item's half-done changes aren't saved with the next item in the batch.
    /// </summary>
    public void DiscardChanges() => context.ChangeTracker.Clear();

    public void Dispose() => context.Dispose();
}
