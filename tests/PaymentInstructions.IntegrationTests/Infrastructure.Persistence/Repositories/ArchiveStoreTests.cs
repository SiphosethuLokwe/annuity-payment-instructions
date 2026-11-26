using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Repositories;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.Infrastructure.Persistence.Repositories;

[Collection(SqlServerTestGroup.Name)]
public sealed class ArchiveStoreTests(SqlServerFixture sql)
{
    private static readonly DateTime CutOff = Builders.Now.AddDays(1);

    [Fact]
    public async Task ArchiveInboxBatchAsync_MovesOnlyFinishedRowsOlderThanTheCutOff()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        InboxMessage processed = Builders.Inbox(1);
        InboxMessage rejected = Builders.Inbox(2);
        InboxMessage received = Builders.Inbox(3);
        InboxMessage failed = Builders.Inbox(4);
        db.InboxMessages.AddRange(processed, rejected, received, failed);
        await db.SaveChangesAsync();
        processed.MarkProcessed(Guid.NewGuid(), Builders.Now);
        rejected.Reject(InboxRejectionReason.InvalidPayload, "bad", null, Builders.Now);
        failed.RecordTransientFailure("ELIGIBILITY_UNAVAILABLE", Builders.Now, Builders.Now, maxAttempts: 1);
        await db.SaveChangesAsync();

        int moved = await new ArchiveStore(db).ArchiveInboxBatchAsync(CutOff, 100, CancellationToken.None);

        Assert.Equal(2, moved);
        Assert.Equal([received.Id, failed.Id], await db.InboxMessages.AsNoTracking().OrderBy(m => m.Id).Select(m => m.Id).ToListAsync());
        Assert.Equal([processed.Id, rejected.Id], await db.Database.SqlQueryRaw<long>("SELECT [Id] AS [Value] FROM [archive].[InboxMessage] ORDER BY [Id]").ToListAsync());
    }

    [Fact]
    public async Task ArchiveRejectedBatchAsync_MovesRejectedMessagesOlderThanTheCutOffOnly()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        InboxRepository inbox = new(db);
        InboxMessage old = Builders.Inbox(1);
        InboxMessage recent = Builders.Inbox(2);
        await inbox.TryAddAsync(old, CancellationToken.None);
        await inbox.TryAddAsync(recent, CancellationToken.None);
        old.Reject(InboxRejectionReason.InvalidPayload, "bad", null, Builders.Now);
        recent.Reject(InboxRejectionReason.InvalidPayload, "bad", null, CutOff.AddHours(1));
        inbox.MoveToRejected(old);
        inbox.MoveToRejected(recent);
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
