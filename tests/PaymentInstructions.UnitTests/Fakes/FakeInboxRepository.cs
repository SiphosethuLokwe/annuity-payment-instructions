using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Repository;

namespace PaymentInstructions.UnitTests.Fakes;

internal sealed class FakeInboxRepository : IInboxRepository
{
    private long _nextId = 1;

    public List<InboxMessage> Messages { get; } = [];

    public Task<bool> TryAddAsync(InboxMessage message, CancellationToken cancellationToken)
    {
        bool duplicate = Messages.Exists(m =>
            (message.EventId is not null && m.EventId == message.EventId)
            || (m.Topic == message.Topic && m.Partition == message.Partition && m.Offset == message.Offset));

        if (duplicate)
        {
            return Task.FromResult(false);
        }

        typeof(InboxMessage).GetProperty(nameof(InboxMessage.Id))!.SetValue(message, _nextId++);
        Messages.Add(message);
        return Task.FromResult(true);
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
}
