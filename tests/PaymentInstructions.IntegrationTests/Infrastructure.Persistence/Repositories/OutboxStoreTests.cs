using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Repositories;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.Infrastructure.Persistence.Repositories;

[Collection(SqlServerTestGroup.Name)]
public sealed class OutboxStoreTests(SqlServerFixture sql)
{
    [Fact]
    public async Task ReadUnpublishedAsync_ReturnsOnlyUnsentRowsOldestFirst()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        db.PaymentInstructions.Add(Builders.Instruction("P-1", "ANN-1"));
        await db.SaveChangesAsync();
        db.PaymentInstructions.Add(Builders.Instruction("P-2", "ANN-2"));
        await db.SaveChangesAsync();
        OutboxStore store = new(db);
        IReadOnlyList<OutboxEnvelope> all = await store.ReadUnpublishedAsync(10, CancellationToken.None);
        await store.MarkPublishedAsync(all[0].Id, Builders.Now, CancellationToken.None);

        IReadOnlyList<OutboxEnvelope> remaining = await store.ReadUnpublishedAsync(10, CancellationToken.None);

        Assert.Equal(2, all.Count);
        Assert.True(all[0].Id < all[1].Id);
        Assert.Equal([all[1].Id], remaining.Select(e => e.Id));
    }

    [Fact]
    public async Task TryTakePublisherLockAsync_AnotherTransactionHoldsIt_IsRefusedUntilThatOneCommits()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext first = SqlServerFixture.CreateContext(connectionString);
        await using PaymentInstructionsDbContext second = SqlServerFixture.CreateContext(connectionString);
        OutboxStore firstStore = new(first);
        OutboxStore secondStore = new(second);

        await using IDbContextTransaction firstTransaction = await first.Database.BeginTransactionAsync();
        bool firstTook = await firstStore.TryTakePublisherLockAsync(CancellationToken.None);
        bool secondTookWhileHeld;
        await using (IDbContextTransaction secondTransaction = await second.Database.BeginTransactionAsync())
        {
            secondTookWhileHeld = await secondStore.TryTakePublisherLockAsync(CancellationToken.None);
        }

        await firstTransaction.CommitAsync();
        await using IDbContextTransaction retry = await second.Database.BeginTransactionAsync();
        bool secondTookAfterCommit = await secondStore.TryTakePublisherLockAsync(CancellationToken.None);

        Assert.True(firstTook);
        Assert.False(secondTookWhileHeld);
        Assert.True(secondTookAfterCommit);
    }

    [Fact]
    public async Task RecordPublishFailureAsync_CountsTheAttemptAndKeepsTheError()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        db.PaymentInstructions.Add(Builders.Instruction());
        await db.SaveChangesAsync();
        OutboxStore store = new(db);
        long id = (await store.ReadUnpublishedAsync(1, CancellationToken.None))[0].Id;

        await store.RecordPublishFailureAsync(id, "broker down", CancellationToken.None);
        await store.RecordPublishFailureAsync(id, "broker down", CancellationToken.None);

        OutboxMessage row = await db.OutboxMessages.AsNoTracking().SingleAsync();
        Assert.Equal(2, row.PublishAttempts);
        Assert.Equal("broker down", row.LastError);
        Assert.Null(row.PublishedAtUtc);
    }

    [Fact]
    public async Task GetOldestUnpublishedCreatedAtAsync_NothingUnsent_IsNull()
    {
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(await sql.CreateDatabaseAsync());

        Assert.Null(await new OutboxStore(db).GetOldestUnpublishedCreatedAtAsync(CancellationToken.None));
    }
}
