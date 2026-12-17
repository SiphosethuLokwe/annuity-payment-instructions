using PaymentInstructions.Domain.Repository;

namespace PaymentInstructions.Domain.UnitOfWork;

/// <summary>
/// Saving also turns every recorded status transition into an audit row and an outbox event,
/// and every recorded inbox rejection into an outbox event, in the same database transaction.
/// </summary>
/// <remarks>
/// The repositories only stage changes; this is the one place they are written, so a change and its audit row and
/// event are all saved or none are. Created by <see cref="IUnitOfWorkFactory{TUnitOfWork}"/> (TFG pattern) over its own
/// EF Core DbContext, which is disposed with it. Implemented by <c>PaymentInstructionsUnitOfWork</c>.
/// </remarks>
public interface IPaymentInstructionsUnitOfWork : IDisposable
{
    IInboxRepository InboxRepository { get; }

    IPaymentInstructionRepository PaymentInstructionRepository { get; }

    IReferenceGenerator ReferenceGenerator { get; }

    IOutboxStore OutboxStore { get; }

    IArchiveStore ArchiveStore { get; }

    /// <summary>
    /// Writes every staged change (plus its audit rows and outbox events) in one database transaction.
    /// Throws <c>ConcurrencyConflictException</c> if someone else changed a row first, or
    /// <c>DuplicateKeyException</c> if a unique index refused it.
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> inside one database transaction and commits it at the end. If the work throws,
    /// nothing is committed (the transaction is rolled back when it is disposed).
    /// </summary>
    /// <remarks>
    /// Used where locks must be held across several steps: the claims (lock rows, defer or mark them, save) in the
    /// inbox, submit and reconcile jobs, and the outbox publisher, whose single-publisher lock lasts as long as the
    /// transaction.
    /// </remarks>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>Forgets tracked changes after a failed save so the next unit of work starts clean.</summary>
    /// <remarks>
    /// Without it, a failed change would still be staged and be written by the next, unrelated save. Called in the
    /// catch blocks of the handlers.
    /// </remarks>
    void DiscardChanges();
}
