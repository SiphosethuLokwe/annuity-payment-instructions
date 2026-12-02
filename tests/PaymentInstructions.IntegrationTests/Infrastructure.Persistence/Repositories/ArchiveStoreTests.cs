using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Repositories;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.Infrastructure.Persistence.Repositories;

/// <summary>
/// Tests for <see cref="ArchiveStore"/>: moving finished rows from the working tables into the <c>archive</c> schema.
/// </summary>
/// <remarks>
/// Only finished rows older than the cut-off move (Processed inbox messages, rejected messages, published outbox
/// events). Rows still in progress or recent ones stay, and the move happens in batches so it never locks the tables
/// for long.
/// </remarks>
[Collection(SqlServerTestGroup.Name)]
public sealed class ArchiveStoreTests(SqlServerFixture sql)
{
    /// <summary>
    /// Rows finished before this time are old enough to archive.
    /// </summary>
    private static readonly DateTime CutOff = Builders.Now.AddDays(1);

    /// <summary>
    /// Only Processed messages move. Received (still to do) and Failed (someone may need to look at it) stay in the
    /// inbox.
    /// </summary>
    [Fact]
    public async Task ArchiveInboxBatchAsync_MovesOnlyProcessedRowsOlderThanTheCutOff()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        InboxMessage processed = Builders.Inbox(1);
        InboxMessage received = Builders.Inbox(3);
        InboxMessage failed = Builders.Inbox(4);
        db.InboxMessages.AddRange(processed, received, failed);
        await db.SaveChangesAsync();
        processed.MarkProcessed(Guid.NewGuid(), Builders.Now);
        failed.RecordTransientFailure("ELIGIBILITY_UNAVAILABLE", Builders.Now, Builders.Now, maxAttempts: 1);
        await db.SaveChangesAsync();

        int moved = await new ArchiveStore(db).ArchiveInboxBatchAsync(CutOff, 100, CancellationToken.None);

        Assert.Equal(1, moved);
        Assert.Equal([received.Id, failed.Id], await db.InboxMessages.AsNoTracking().OrderBy(m => m.Id).Select(m => m.Id).ToListAsync());
        Assert.Equal([processed.Id], await db.Database.SqlQueryRaw<long>("SELECT [Id] AS [Value] FROM [archive].[InboxMessage] ORDER BY [Id]").ToListAsync());
    }

    [Fact]
    public async Task ArchiveRejectedBatchAsync_MovesRejectedMessagesOlderThanTheCutOffOnly()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        InboxRepository inbox = new(db);
        InboxMessage old = Builders.Inbox(1);
        InboxMessage recent = Builders.Inbox(2);
        inbox.Add(old);
        inbox.Add(recent);
        await db.SaveChangesAsync();
        inbox.MoveToRejected(old, old.Reject(InboxRejectionReason.InvalidPayload, "bad", null, Builders.Now));
        inbox.MoveToRejected(recent, recent.Reject(InboxRejectionReason.InvalidPayload, "bad", null, CutOff.AddHours(1)));
        await db.SaveChangesAsync();

        int moved = await new ArchiveStore(db).ArchiveRejectedBatchAsync(CutOff, 100, CancellationToken.None);

        Assert.Equal(1, moved);
        Assert.Equal([recent.Id], await db.RejectedInboxMessages.AsNoTracking().Select(m => m.Id).ToListAsync());
        Assert.Equal([old.Id], await db.Database.SqlQueryRaw<long>("SELECT [Id] AS [Value] FROM [archive].[RejectedInboxMessage]").ToListAsync());
    }

    [Fact]
    public async Task ArchiveInboxBatchAsync_RowsNewerThanTheCutOff_StayHot()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        InboxMessage processed = Builders.Inbox(1);
        db.InboxMessages.Add(processed);
        await db.SaveChangesAsync();
        processed.MarkProcessed(Guid.NewGuid(), Builders.Now);
        await db.SaveChangesAsync();

        int moved = await new ArchiveStore(db).ArchiveInboxBatchAsync(Builders.Now.AddDays(-1), 100, CancellationToken.None);

        Assert.Equal(0, moved);
    }

    /// <summary>
    /// An event that hasn't been sent yet must never be archived, or it would never be sent.
    /// </summary>
    [Fact]
    public async Task ArchiveOutboxBatchAsync_MovesPublishedRowsAndNeverUnpublishedOnes()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        db.PaymentInstructions.Add(Builders.Instruction("P-1", "ANN-1"));
        db.PaymentInstructions.Add(Builders.Instruction("P-2", "ANN-2"));
        await db.SaveChangesAsync();
        OutboxStore outbox = new(db);
        long publishedId = (await outbox.ReadUnpublishedAsync(1, CancellationToken.None))[0].Id;
        await outbox.MarkPublishedAsync(publishedId, Builders.Now, CancellationToken.None);

        int moved = await new ArchiveStore(db).ArchiveOutboxBatchAsync(CutOff, 100, CancellationToken.None);

        Assert.Equal(1, moved);
        Assert.Equal(1, await db.OutboxMessages.CountAsync(m => m.PublishedAtUtc == null));
        Assert.Equal([publishedId], await db.Database.SqlQueryRaw<long>("SELECT [Id] AS [Value] FROM [archive].[OutboxMessage]").ToListAsync());
    }

    [Fact]
    public async Task ArchiveOutboxBatchAsync_MoreRowsThanTheBatch_MovesOneBatchOnly()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        for (int i = 0; i < 5; i++)
        {
            db.PaymentInstructions.Add(Builders.Instruction($"P-{i}", $"ANN-{i}"));
        }

        await db.SaveChangesAsync();
        await db.OutboxMessages.ExecuteUpdateAsync(s => s.SetProperty(m => m.PublishedAtUtc, Builders.Now));

        int moved = await new ArchiveStore(db).ArchiveOutboxBatchAsync(CutOff, 2, CancellationToken.None);

        Assert.Equal(2, moved);
        Assert.Equal(3, await db.OutboxMessages.CountAsync());
    }
}
