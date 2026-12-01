using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;

namespace PaymentInstructions.UnitTests.Fakes;

/// <summary>
/// An in-memory inbox that behaves like the real repository plus database, including the unique indexes on event id
/// and Kafka position.
/// </summary>
/// <remarks>
/// Like EF, changes are only staged until the fake unit of work saves them, so tests can prove what happens when a
/// save fails.
/// </remarks>
internal sealed class FakeInboxRepository : IInboxRepository
{
    private long _nextId = 1;

    /// <summary>The InboxMessage table.</summary>
    public List<InboxMessage> Messages { get; } = [];

    /// <summary>The RejectedInboxMessage table.</summary>
    public List<RejectedInboxMessage> Rejected { get; } = [];

    /// <summary>Messages removed from the inbox; a real save still sees them (EF tracks them as Deleted).</summary>
    public List<InboxMessage> Removed { get; } = [];

    /// <summary>Added but not yet saved (EF's Added state).</summary>
    public List<InboxMessage> Pending { get; } = [];

    /// <summary>
    /// Stages a new message; it only reaches the table on save.
    /// </summary>
    public void Add(InboxMessage message) => Pending.Add(message);

    /// <summary>Puts a message straight in the table (test set-up, or a redelivery that slipped past the checks).</summary>
    public void Seed(InboxMessage message)
    {
        typeof(InboxMessage).GetProperty(nameof(InboxMessage.Id))!.SetValue(message, _nextId++);
        Messages.Add(message);
    }

    /// <summary>Called by the fake unit of work's save: what the unique indexes would refuse is refused.</summary>
    public void CommitPending()
    {
        List<InboxMessage> pending = [.. Pending];
        Pending.Clear();
        foreach (InboxMessage message in pending)
        {
            if (Messages.Exists(m => SameEventOrPosition(m.EventId, m.Topic, m.Partition, m.Offset, message)))
            {
                throw new DuplicateKeyException("UX_InboxMessage_EventId");
            }

            Seed(message);
        }
    }

    /// <summary>
    /// Throws away staged changes, like discarding EF's change tracker after a failed save.
    /// </summary>
    public void DiscardPending()
    {
        Pending.Clear();
        NewlyRejected.ForEach(r => Rejected.Remove(r));
        NewlyRejected.Clear();
    }

    /// <summary>
    /// Received messages that are due, oldest due first, up to the batch size. No real locking here; the SQL Server
    /// tests cover that.
    /// </summary>
    public Task<IReadOnlyList<InboxMessage>> LockDueAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InboxMessage>>([.. Messages
            .Where(m => m.Status == InboxMessageStatus.Received && m.NextAttemptAtUtc <= nowUtc)
            .OrderBy(m => m.NextAttemptAtUtc)
            .Take(batchSize)]);

    /// <summary>
    /// A message in the table by id.
    /// </summary>
    public Task<InboxMessage?> GetAsync(long id, CancellationToken cancellationToken) =>
        Task.FromResult(Messages.Find(m => m.Id == id));

    /// <summary>
    /// Whether the same event (by id or Kafka position) is already in the rejected table.
    /// </summary>
    public Task<bool> IsAlreadyRejectedAsync(InboxMessage message, CancellationToken cancellationToken) =>
        Task.FromResult(Rejected.Exists(r => SameEventOrPosition(r.EventId, r.Topic, r.Partition, r.Offset, message)));

    /// <summary>Rejected since the last save: a real save writes a rejection event for each (EF's Added state).</summary>
    public List<RejectedInboxMessage> NewlyRejected { get; } = [];

    /// <summary>
    /// Moves a message from the inbox to the rejected table.
    /// </summary>
    public void MoveToRejected(InboxMessage message, RejectedInboxMessage rejected)
    {
        Rejected.Add(rejected);
        NewlyRejected.Add(rejected);
        Remove(message);
    }

    /// <summary>
    /// Removes a redelivered copy of an already-rejected message.
    /// </summary>
    public void RemoveDuplicate(InboxMessage message) => Remove(message);

    /// <summary>
    /// Takes a message out of the table and remembers it was removed.
    /// </summary>
    private void Remove(InboxMessage message)
    {
        Messages.Remove(message);
        Removed.Add(message);
    }

    /// <summary>
    /// The fake's version of the two unique indexes: same event id, or same topic, partition and offset.
    /// </summary>
    private static bool SameEventOrPosition(Guid? eventId, string topic, int partition, long offset, InboxMessage message) =>
        (message.EventId is not null && eventId == message.EventId)
        || (topic == message.Topic && partition == message.Partition && offset == message.Offset);
}
