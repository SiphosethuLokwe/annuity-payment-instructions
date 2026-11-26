using PaymentInstructions.Domain.Entities;

namespace PaymentInstructions.Domain.Repository;

public interface IInboxRepository
{
    /// <summary>
    /// Saves the message immediately. Returns false when the event or the Kafka offset was already saved,
    /// either still in the inbox or already rejected and moved out.
    /// </summary>
    Task<bool> TryAddAsync(InboxMessage message, CancellationToken cancellationToken);

    /// <summary>Locks due Received rows (UPDLOCK, READPAST), pushes their next attempt forward and returns their ids.</summary>
    Task<IReadOnlyList<long>> ClaimDueAsync(int batchSize, DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken cancellationToken);

    Task<InboxMessage?> GetAsync(long id, CancellationToken cancellationToken);

    /// <summary>True when the same event (or, without an event id, the same Kafka position) was already rejected.</summary>
    Task<bool> IsAlreadyRejectedAsync(InboxMessage message, CancellationToken cancellationToken);

    /// <summary>
    /// Moves a rejected message from InboxMessage to RejectedInboxMessage. Nothing is written until the unit of
    /// work saves, and that same save writes the rejection event to the outbox.
    /// </summary>
    void MoveToRejected(InboxMessage message);

    /// <summary>Deletes a redelivered copy of a message that was already handled; saved by the unit of work.</summary>
    void RemoveDuplicate(InboxMessage message);
}
