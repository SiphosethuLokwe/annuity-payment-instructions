using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Sql;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

/// <summary>Reads and writes the inbox (<c>dbo.InboxMessage</c>) and the rejected messages table.</summary>
internal sealed class InboxRepository(PaymentInstructionsDbContext db) : IInboxRepository
{
    /// <summary>Queues a new inbox row for the next save.</summary>
    /// <remarks>Called by the Kafka consumer (<c>AnnuityActivatedHandler</c>) for every message it reads.</remarks>
    public void Add(InboxMessage message) => db.InboxMessages.Add(message);

    /// <summary>
    /// Claims up to <paramref name="batchSize"/> Received messages that are due, oldest first, and locks them until the
    /// surrounding transaction commits (see <c>InstructionSql.LockDueInbox</c>).
    /// </summary>
    /// <remarks>
    /// Called by <c>CreateInstructionFromInboxHandler</c> inside <c>ExecuteInTransactionAsync</c>; without a
    /// transaction the locks would be released straight away. Rows another worker has locked are skipped, not waited for.
    /// </remarks>
    public async Task<IReadOnlyList<InboxMessage>> LockDueAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        await db.InboxMessages
            .FromSqlRaw(
                InstructionSql.LockDueInbox,
                new SqlParameter("@batchSize", System.Data.SqlDbType.Int) { Value = batchSize },
                new SqlParameter("@nowUtc", System.Data.SqlDbType.DateTime2) { Value = nowUtc })
            .ToListAsync(cancellationToken);

    /// <summary>Loads one inbox message by id, or null if it's gone (for example moved to the rejected table).</summary>
    /// <remarks>Called by <c>CreateInstructionFromInboxHandler</c> to process each claimed message on its own.</remarks>
    public Task<InboxMessage?> GetAsync(long id, CancellationToken cancellationToken) =>
        db.InboxMessages.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    /// <summary>
    /// True if the same message is already in the rejected table: matched by event id when it has one, otherwise
    /// by Kafka topic, partition and offset.
    /// </summary>
    /// <remarks>
    /// The inbox and the rejected table each have their own unique indexes, so a redelivery of a message that was
    /// already rejected (and moved out of the inbox) would otherwise be accepted as new. Called by
    /// <c>AnnuityActivatedHandler</c> and <c>CreateInstructionFromInboxHandler</c>.
    /// </remarks>
    public Task<bool> IsAlreadyRejectedAsync(InboxMessage message, CancellationToken cancellationToken) =>
        message.EventId is { } eventId
            ? db.RejectedInboxMessages.AnyAsync(r => r.EventId == eventId, cancellationToken)
            : db.RejectedInboxMessages.AnyAsync(r => r.Topic == message.Topic && r.Partition == message.Partition && r.Offset == message.Offset, cancellationToken);

    /// <summary>Adds the rejected row and deletes the inbox row, in the same save (so the message is in exactly one table).</summary>
    /// <remarks>Called by <c>CreateInstructionFromInboxHandler</c> when it rejects a message. The rejection event is added by the DbContext on save.</remarks>
    public void MoveToRejected(InboxMessage message, RejectedInboxMessage rejected)
    {
        db.RejectedInboxMessages.Add(rejected);
        db.InboxMessages.Remove(message);
    }

    /// <summary>Deletes an inbox row that turned out to be a copy of a message already rejected.</summary>
    /// <remarks>Called by <c>CreateInstructionFromInboxHandler</c>. No new rejection event: the original already sent one.</remarks>
    public void RemoveDuplicate(InboxMessage message) => db.InboxMessages.Remove(message);
}
