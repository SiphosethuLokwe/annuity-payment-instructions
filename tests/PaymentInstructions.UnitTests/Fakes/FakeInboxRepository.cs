using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;

namespace PaymentInstructions.UnitTests.Fakes;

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

    public void DiscardPending()
    {
        Pending.Clear();
        NewlyRejected.ForEach(r => Rejected.Remove(r));
        NewlyRejected.Clear();
    }

    public Task<IReadOnlyList<InboxMessage>> LockDueAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InboxMessage>>([.. Messages
            .Where(m => m.Status == InboxMessageStatus.Received && m.NextAttemptAtUtc <= nowUtc)
            .OrderBy(m => m.NextAttemptAtUtc)
            .Take(batchSize)]);

    public Task<InboxMessage?> GetAsync(long id, CancellationToken cancellationToken) =>
        Task.FromResult(Messages.Find(m => m.Id == id));

    public Task<bool> IsAlreadyRejectedAsync(InboxMessage message, CancellationToken cancellationToken) =>
        Task.FromResult(Rejected.Exists(r => SameEventOrPosition(r.EventId, r.Topic, r.Partition, r.Offset, message)));

    /// <summary>Rejected since the last save: a real save writes a rejection event for each (EF's Added state).</summary>
    public List<RejectedInboxMessage> NewlyRejected { get; } = [];

    public void MoveToRejected(InboxMessage message, RejectedInboxMessage rejected)
    {
        Rejected.Add(rejected);
        NewlyRejected.Add(rejected);
        Remove(message);
    }

    public void RemoveDuplicate(InboxMessage message) => Remove(message);

    private void Remove(InboxMessage message)
    {
        Messages.Remove(message);
        Removed.Add(message);
    }

    private static bool SameEventOrPosition(Guid? eventId, string topic, int partition, long offset, InboxMessage message) =>
        (message.EventId is not null && eventId == message.EventId)
        || (topic == message.Topic && partition == message.Partition && offset == message.Offset);
}
