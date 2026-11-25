using PaymentInstructions.Domain.Inbox;

namespace PaymentInstructions.Application.Abstractions;

public interface IInboxRepository
{
    /// <summary>Saves the message immediately. Returns false when the event or the Kafka offset was already saved.</summary>
    Task<bool> TryAddAsync(InboxMessage message, CancellationToken cancellationToken);

    /// <summary>Locks due Received rows (UPDLOCK, READPAST), pushes their next attempt forward and returns their ids.</summary>
    Task<IReadOnlyList<long>> ClaimDueAsync(int batchSize, DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken cancellationToken);

    Task<InboxMessage?> GetAsync(long id, CancellationToken cancellationToken);
}
