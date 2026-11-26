namespace PaymentInstructions.Domain.UnitOfWork;

/// <summary>
/// Saving also turns every recorded status transition into an audit row and an outbox event,
/// and every recorded inbox rejection into an outbox event, in the same database transaction.
/// </summary>
public interface IPaymentInstructionsUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>Forgets tracked changes after a failed save so the next unit of work starts clean.</summary>
    void DiscardChanges();
}
