using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Repository;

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

    public Task<bool> TryAddAsync(InboxMessage message, CancellationToken cancellationToken)
    {
        bool duplicate = Messages.Exists(m => SameEventOrPosition(m.EventId, m.Topic, m.Partition, m.Offset, message))
            || Rejected.Exists(r => SameEventOrPosition(r.EventId, r.Topic, r.Partition, r.Offset, message));

        if (duplicate)
        {
            return Task.FromResult(false);
        }

        AddBypassingDuplicateChecks(message);
        return Task.FromResult(true);
    }

    /// <summary>Simulates a redelivery that slipped in while the original was being moved out of the inbox.</summary>
    public void AddBypassingDuplicateChecks(InboxMessage message)
    {
        typeof(InboxMessage).GetProperty(nameof(InboxMessage.Id))!.SetValue(message, _nextId++);
        Messages.Add(message);
    }

    public Task<IReadOnlyList<long>> ClaimDueAsync(int batchSize, DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken cancellationToken)
    {
        List<InboxMessage> due = [.. Messages
            .Where(m => m.Status == InboxMessageStatus.Received && m.NextAttemptAtUtc <= nowUtc)
            .OrderBy(m => m.NextAttemptAtUtc)
            .Take(batchSize)];

        foreach (InboxMessage message in due)
        {
            message.Defer(claimedUntilUtc);
        }

        return Task.FromResult<IReadOnlyList<long>>([.. due.Select(m => m.Id)]);
    }

    public Task<InboxMessage?> GetAsync(long id, CancellationToken cancellationToken) =>
        Task.FromResult(Messages.Find(m => m.Id == id));

    public Task<bool> IsAlreadyRejectedAsync(InboxMessage message, CancellationToken cancellationToken) =>
        Task.FromResult(Rejected.Exists(r => SameEventOrPosition(r.EventId, r.Topic, r.Partition, r.Offset, message)));

    public void MoveToRejected(InboxMessage message)
    {
        Rejected.Add(RejectedInboxMessage.From(message));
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
