using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Repositories;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.Infrastructure.Persistence.Repositories;

[Collection(SqlServerTestGroup.Name)]
public sealed class InboxRepositoryTests(SqlServerFixture sql)
{
    [Fact]
    public async Task TryAddAsync_SameEventIdTwice_SavesOnceAndReturnsFalse()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        Guid eventId = Guid.NewGuid();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        InboxRepository repository = new(db);

        bool first = await repository.TryAddAsync(Builders.Inbox(1, eventId), CancellationToken.None);
        bool second = await repository.TryAddAsync(Builders.Inbox(2, eventId), CancellationToken.None);

        Assert.True(first);
        Assert.False(second);
        Assert.Equal(1, await db.InboxMessages.CountAsync());
    }

    [Fact]
    public async Task TryAddAsync_SameOffsetRedelivered_SavesOnceEvenWithoutAnEventId()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        InboxRepository repository = new(db);
        InboxMessage malformed = InboxMessage.Receive(null, "annuities.activated.v1", 0, 7, "{broken", Builders.Now);
        InboxMessage redelivered = InboxMessage.Receive(null, "annuities.activated.v1", 0, 7, "{broken", Builders.Now);

        await repository.TryAddAsync(malformed, CancellationToken.None);
        bool second = await repository.TryAddAsync(redelivered, CancellationToken.None);

        Assert.False(second);
        Assert.Equal(1, await db.InboxMessages.CountAsync());
    }

    [Fact]
    public async Task TryAddAsync_TwoMalformedMessagesAtDifferentOffsets_BothSaved()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        InboxRepository repository = new(db);

        await repository.TryAddAsync(InboxMessage.Receive(null, "annuities.activated.v1", 0, 1, "x", Builders.Now), CancellationToken.None);
        await repository.TryAddAsync(InboxMessage.Receive(null, "annuities.activated.v1", 0, 2, "y", Builders.Now), CancellationToken.None);

        Assert.Equal(2, await db.InboxMessages.CountAsync());
    }

    [Fact]
    public async Task ClaimDueAsync_TwoCreatorsClaimTogether_NeverGetTheSameMessage()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using (PaymentInstructionsDbContext seed = SqlServerFixture.CreateContext(connectionString))
        {
            InboxRepository seeder = new(seed);
            for (int offset = 0; offset < 10; offset++)
            {
                await seeder.TryAddAsync(Builders.Inbox(offset), CancellationToken.None);
            }
        }

        await using PaymentInstructionsDbContext first = SqlServerFixture.CreateContext(connectionString);
        await using PaymentInstructionsDbContext second = SqlServerFixture.CreateContext(connectionString);
        DateTime until = Builders.Now.AddSeconds(30);

        Task<IReadOnlyList<long>> a = new InboxRepository(first).ClaimDueAsync(6, Builders.Now, until, CancellationToken.None);
        Task<IReadOnlyList<long>> b = new InboxRepository(second).ClaimDueAsync(6, Builders.Now, until, CancellationToken.None);
        IReadOnlyList<long>[] claims = await Task.WhenAll(a, b);

        Assert.Empty(claims[0].Intersect(claims[1]));
        Assert.Equal(10, claims[0].Count + claims[1].Count);
    }

    [Fact]
    public async Task ClaimDueAsync_AlreadyClaimed_IsNotHandedOutAgainUntilTheClaimExpires()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        InboxRepository repository = new(db);
        await repository.TryAddAsync(Builders.Inbox(1), CancellationToken.None);

        IReadOnlyList<long> first = await repository.ClaimDueAsync(10, Builders.Now, Builders.Now.AddSeconds(30), CancellationToken.None);
        IReadOnlyList<long> second = await repository.ClaimDueAsync(10, Builders.Now.AddSeconds(5), Builders.Now.AddSeconds(35), CancellationToken.None);
        IReadOnlyList<long> afterExpiry = await repository.ClaimDueAsync(10, Builders.Now.AddSeconds(31), Builders.Now.AddSeconds(61), CancellationToken.None);

        Assert.Single(first);
        Assert.Empty(second);
        Assert.Single(afterExpiry);
    }
}
