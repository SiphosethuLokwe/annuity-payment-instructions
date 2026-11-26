using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Repositories;
using PaymentInstructions.Infrastructure.Persistence.UnitOfWork;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.Infrastructure.Persistence.Repositories;

[Collection(SqlServerTestGroup.Name)]
public sealed class PaymentInstructionRepositoryTests(SqlServerFixture sql)
{
    [Fact]
    public async Task LockDueForSubmissionAsync_TwoWorkersAtOnce_NeverLockTheSameInstruction()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await SeedPendingAsync(connectionString, count: 6);

        await using PaymentInstructionsDbContext first = SqlServerFixture.CreateContext(connectionString);
        await using PaymentInstructionsDbContext second = SqlServerFixture.CreateContext(connectionString);
        PaymentInstructionsUnitOfWork firstUnit = new(first);
        PaymentInstructionsUnitOfWork secondUnit = new(second);
        TaskCompletionSource firstHoldsLocks = new();
        TaskCompletionSource secondFinished = new();

        Task<List<Guid>> a = firstUnit.ExecuteInTransactionAsync(
            async ct =>
            {
                IReadOnlyList<PaymentInstruction> locked = await new PaymentInstructionRepository(first).LockDueForSubmissionAsync(3, Builders.Now, ct);
                firstHoldsLocks.SetResult();
                await secondFinished.Task;
                return locked.Select(i => i.Id).ToList();
            },
            CancellationToken.None);

        await firstHoldsLocks.Task;
        List<Guid> b = await secondUnit.ExecuteInTransactionAsync(
            async ct => (await new PaymentInstructionRepository(second).LockDueForSubmissionAsync(10, Builders.Now, ct)).Select(i => i.Id).ToList(),
            CancellationToken.None);
        secondFinished.SetResult();
        List<Guid> aIds = await a;

        Assert.Equal(3, aIds.Count);
        Assert.Equal(3, b.Count);
        Assert.Empty(aIds.Intersect(b));
    }

    [Fact]
    public async Task LockDueForSubmissionAsync_NotYetDue_IsNotReturned()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await SeedPendingAsync(connectionString, count: 1, now: Builders.Now.AddMinutes(5));
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);

        IReadOnlyList<PaymentInstruction> due = await new PaymentInstructionsUnitOfWork(db).ExecuteInTransactionAsync(
            ct => new PaymentInstructionRepository(db).LockDueForSubmissionAsync(10, Builders.Now, ct),
            CancellationToken.None);

        Assert.Empty(due);
    }

    [Fact]
    public async Task LockDueForReconciliationAsync_ReturnsDueUnknownAndExpiredLeasesOnly()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        PaymentInstruction unknown = Builders.Instruction("P-1", "ANN-1");
        unknown.ClaimForSubmission(Builders.Now, TimeSpan.FromSeconds(30), "test");
        unknown.MarkOutcomeUnknown("TIMEOUT", Builders.Now, Builders.Now, "test");
        PaymentInstruction expiredLease = Builders.Instruction("P-2", "ANN-2");
        expiredLease.ClaimForSubmission(Builders.Now.AddMinutes(-5), TimeSpan.FromSeconds(30), "test");
        PaymentInstruction liveLease = Builders.Instruction("P-3", "ANN-3");
        liveLease.ClaimForSubmission(Builders.Now, TimeSpan.FromSeconds(30), "test");
        PaymentInstruction pending = Builders.Instruction("P-4", "ANN-4");

        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        db.PaymentInstructions.AddRange(unknown, expiredLease, liveLease, pending);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        IReadOnlyList<PaymentInstruction> due = await new PaymentInstructionsUnitOfWork(db).ExecuteInTransactionAsync(
            ct => new PaymentInstructionRepository(db).LockDueForReconciliationAsync(10, Builders.Now, ct),
            CancellationToken.None);

        Assert.Equal(["P-1", "P-2"], due.Select(i => i.Reference).Order());
    }

    [Fact]
    public async Task HasActiveInstructionAsync_OnlyFailedExists_IsFalse()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        PaymentInstruction failed = Builders.Instruction();
        failed.ClaimForSubmission(Builders.Now, TimeSpan.FromSeconds(30), "test");
        failed.MarkFailed("X", Builders.Now, "test");
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        db.PaymentInstructions.Add(failed);
        await db.SaveChangesAsync();

        Assert.False(await new PaymentInstructionRepository(db).HasActiveInstructionAsync("ANN-100245", CancellationToken.None));
    }

    private static async Task SeedPendingAsync(string connectionString, int count, DateTime? now = null)
    {
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        for (int i = 0; i < count; i++)
        {
            db.PaymentInstructions.Add(Builders.Instruction($"P-{i}", $"ANN-{i}", now));
        }

        await db.SaveChangesAsync();
    }
}
