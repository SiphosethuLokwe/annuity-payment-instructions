using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Repositories;
using PaymentInstructions.Infrastructure.Persistence.UnitOfWork;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.Infrastructure.Persistence.Repositories;

/// <summary>The repository only stages changes; the unit of work saves them (the same as every other repository).</summary>
[Collection(SqlServerTestGroup.Name)]
public sealed class InboxRepositoryTests(SqlServerFixture sql)
{
    /// <summary>
    /// The unique index on <c>EventId</c> catches an event the producer published twice.
    /// </summary>
    [Fact]
    public async Task Add_SameEventIdTwice_SecondSaveIsRefusedAsADuplicate()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        Guid eventId = Guid.NewGuid();
        await SaveAsync(connectionString, Builders.Inbox(1, eventId));

        await Assert.ThrowsAsync<DuplicateKeyException>(() => SaveAsync(connectionString, Builders.Inbox(2, eventId)));

        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        Assert.Equal(1, await db.InboxMessages.CountAsync());
    }

    /// <summary>
    /// The unique index on topic, partition and offset catches a Kafka redelivery, even when the message is so broken
    /// it has no event id.
    /// </summary>
    [Fact]
    public async Task Add_SameOffsetRedelivered_IsRefusedEvenWithoutAnEventId()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await SaveAsync(connectionString, InboxMessage.Receive(null, "annuities.activated.v1", 0, 7, "{broken", Builders.Now, null));

        await Assert.ThrowsAsync<DuplicateKeyException>(
            () => SaveAsync(connectionString, InboxMessage.Receive(null, "annuities.activated.v1", 0, 7, "{broken", Builders.Now, null)));
    }

    /// <summary>
    /// Two different broken messages (no event id) are both kept: the event-id index is filtered to non-null ids, so
    /// missing ids don't clash.
    /// </summary>
    [Fact]
    public async Task Add_TwoMalformedMessagesAtDifferentOffsets_BothSaved()
    {
        string connectionString = await sql.CreateDatabaseAsync();

        await SaveAsync(connectionString, InboxMessage.Receive(null, "annuities.activated.v1", 0, 1, "x", Builders.Now, null));
        await SaveAsync(connectionString, InboxMessage.Receive(null, "annuities.activated.v1", 0, 2, "y", Builders.Now, null));

        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        Assert.Equal(2, await db.InboxMessages.CountAsync());
    }

    [Fact]
    public async Task MoveToRejected_OneSave_RowLeavesTheInboxAndTheRejectionEventIsWritten()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        InboxRepository repository = new(db);
        PaymentInstructionsUnitOfWork unitOfWork = new(db);
        InboxMessage message = Builders.Inbox(1);
        repository.Add(message);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);

        repository.MoveToRejected(message, message.Reject(InboxRejectionReason.NotEligible, "Annuity is suspended.", "ANN-200001", Builders.Now));
        await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.Equal(0, await db.InboxMessages.CountAsync());
        RejectedInboxMessage rejected = await db.RejectedInboxMessages.AsNoTracking().SingleAsync();
        Assert.Equal(message.Id, rejected.Id);
        Assert.Equal(InboxRejectionReason.NotEligible, rejected.Reason);
        Assert.Equal("ANN-200001", rejected.AnnuityId);
        Assert.Equal(1, await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM [dbo].[OutboxMessage] WHERE [Topic] LIKE '%rejections%'").SingleAsync());
    }

    [Fact]
    public async Task IsAlreadyRejectedAsync_RejectedEventRedelivered_IsRecognisedByEventId()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        Guid eventId = Guid.NewGuid();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        InboxRepository repository = new(db);
        await RejectAsync(db, repository, Builders.Inbox(1, eventId));

        Assert.True(await repository.IsAlreadyRejectedAsync(Builders.Inbox(2, eventId), CancellationToken.None));
        Assert.False(await repository.IsAlreadyRejectedAsync(Builders.Inbox(3, Guid.NewGuid()), CancellationToken.None));
    }

    [Fact]
    public async Task IsAlreadyRejectedAsync_MalformedMessageRedeliveredAtTheSameOffset_IsRecognised()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        InboxRepository repository = new(db);
        await RejectAsync(db, repository, InboxMessage.Receive(null, "annuities.activated.v1", 0, 7, "{broken", Builders.Now, null));

        bool sameOffset = await repository.IsAlreadyRejectedAsync(InboxMessage.Receive(null, "annuities.activated.v1", 0, 7, "{broken", Builders.Now, null), CancellationToken.None);
        bool otherOffset = await repository.IsAlreadyRejectedAsync(InboxMessage.Receive(null, "annuities.activated.v1", 0, 8, "{broken", Builders.Now, null), CancellationToken.None);

        Assert.True(sameOffset);
        Assert.False(otherOffset);
    }

    /// <summary>
    /// Two workers claiming at the same moment split the messages between them with no overlap (<c>UPDLOCK,
    /// READPAST</c>): each message is processed by one worker only.
    /// </summary>
    [Fact]
    public async Task LockDueAsync_TwoCreatorsClaimTogether_NeverGetTheSameMessage()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        for (int offset = 0; offset < 10; offset++)
        {
            await SaveAsync(connectionString, Builders.Inbox(offset));
        }

        await using PaymentInstructionsDbContext first = SqlServerFixture.CreateContext(connectionString);
        await using PaymentInstructionsDbContext second = SqlServerFixture.CreateContext(connectionString);
        DateTime until = Builders.Now.AddSeconds(30);

        Task<IReadOnlyList<long>> a = ClaimAsync(first, 6, Builders.Now, until);
        Task<IReadOnlyList<long>> b = ClaimAsync(second, 6, Builders.Now, until);
        IReadOnlyList<long>[] claims = await Task.WhenAll(a, b);

        Assert.Empty(claims[0].Intersect(claims[1]));
        Assert.Equal(10, claims[0].Count + claims[1].Count);
    }

    /// <summary>
    /// After a claim, the message is hidden until the claim time (30 s) passes, then it is due again. This is what
    /// <c>Defer</c> does, and how a message held by a crashed worker is picked up again.
    /// </summary>
    [Fact]
    public async Task LockDueAsync_AlreadyClaimed_IsNotHandedOutAgainUntilTheClaimExpires()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await SaveAsync(connectionString, Builders.Inbox(1));
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);

        IReadOnlyList<long> first = await ClaimAsync(db, 10, Builders.Now, Builders.Now.AddSeconds(30));
        IReadOnlyList<long> second = await ClaimAsync(db, 10, Builders.Now.AddSeconds(5), Builders.Now.AddSeconds(35));
        IReadOnlyList<long> afterExpiry = await ClaimAsync(db, 10, Builders.Now.AddSeconds(31), Builders.Now.AddSeconds(61));

        Assert.Single(first);
        Assert.Empty(second);
        Assert.Single(afterExpiry);
    }

    /// <summary>
    /// Adds one message to the inbox and saves it through the real unit of work.
    /// </summary>
    private static async Task SaveAsync(string connectionString, InboxMessage message)
    {
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        new InboxRepository(db).Add(message);
        await new PaymentInstructionsUnitOfWork(db).SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>
    /// Saves a message, then moves it to the rejected table, as the instruction creator does with a bad payload.
    /// </summary>
    private static async Task RejectAsync(PaymentInstructionsDbContext db, InboxRepository repository, InboxMessage message)
    {
        PaymentInstructionsUnitOfWork unitOfWork = new(db);
        repository.Add(message);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
        repository.MoveToRejected(message, message.Reject(InboxRejectionReason.InvalidPayload, "bad", null, Builders.Now));
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>The same claim the instruction creator makes: lock inside a transaction, push the next attempt forward, save.</summary>
    private static Task<IReadOnlyList<long>> ClaimAsync(PaymentInstructionsDbContext db, int batchSize, DateTime nowUtc, DateTime claimedUntilUtc)
    {
        PaymentInstructionsUnitOfWork unitOfWork = new(db);
        return unitOfWork.ExecuteInTransactionAsync<IReadOnlyList<long>>(
            async ct =>
            {
                IReadOnlyList<InboxMessage> due = await new InboxRepository(db).LockDueAsync(batchSize, nowUtc, ct);
                foreach (InboxMessage message in due)
                {
                    message.Defer(claimedUntilUtc);
                }

                await unitOfWork.SaveChangesAsync(ct);
                return [.. due.Select(m => m.Id)];
            },
            CancellationToken.None);
    }
}
