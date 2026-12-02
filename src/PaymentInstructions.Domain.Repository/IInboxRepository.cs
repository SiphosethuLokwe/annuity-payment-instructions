using PaymentInstructions.Domain.Entities;

namespace PaymentInstructions.Domain.Repository;

/// <summary>Like every repository here, it only stages changes; the unit of work saves them.</summary>
public interface IInboxRepository
{
    /// <summary>
    /// Stages a new message. When the unit of work saves, the unique indexes on EventId and on the Kafka
    /// position refuse a duplicate with <c>DuplicateKeyException</c>.
    /// </summary>
    void Add(InboxMessage message);

    /// <summary>
    /// Locks due Received rows with UPDLOCK, READPAST so two creators never get the same row. Call it inside
    /// the unit of work's transaction: the locks are held until that transaction commits.
    /// </summary>
    Task<IReadOnlyList<InboxMessage>> LockDueAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Loads one inbox message by id, or null if it has gone. Used by <c>CreateInstructionFromInboxHandler</c> to load
    /// each claimed message on its own, so one bad message doesn't spoil the rest of the batch.
    /// </summary>
    Task<InboxMessage?> GetAsync(long id, CancellationToken cancellationToken);

    /// <summary>True when the same event (or, without an event id, the same Kafka position) was already rejected.</summary>
    /// <remarks>
    /// Needed because a rejected message leaves the inbox, so the inbox's unique indexes can no longer catch a
    /// redelivery of it. Checked by <c>AnnuityActivatedHandler</c> (before saving) and by
    /// <c>CreateInstructionFromInboxHandler</c> (for a copy that slipped in while the original was being rejected).
    /// </remarks>
    Task<bool> IsAlreadyRejectedAsync(InboxMessage message, CancellationToken cancellationToken);

    /// <summary>
    /// Moves a rejected message from InboxMessage to RejectedInboxMessage. Nothing is written until the unit of
    /// work saves, and that same save writes the rejection event to the outbox.
    /// </summary>
    void MoveToRejected(InboxMessage message, RejectedInboxMessage rejected);

    /// <summary>Deletes a redelivered copy of a message that was already handled; saved by the unit of work.</summary>
    void RemoveDuplicate(InboxMessage message);
}
