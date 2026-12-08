using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Repositories;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.Infrastructure.Persistence.Repositories;

/// <summary>
/// Tests for <see cref="PaymentInstructionReadStore"/>, the read-only queries behind the status API and the metrics.
/// </summary>
[Collection(SqlServerTestGroup.Name)]
public sealed class PaymentInstructionReadStoreTests(SqlServerFixture sql)
{
    /// <summary>
    /// For the timeout story (Pending, Submitting, Unknown, Succeeded), the history returns every step in order, with
    /// status names and who made each change.
    /// </summary>
    [Fact]
    public async Task GetHistoryAsync_TimeoutScenario_ReturnsEveryChangeInOrderWithNames()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        PaymentInstruction instruction = Builders.Instruction();
        instruction.ClaimForSubmission(Builders.Now, TimeSpan.FromSeconds(30), "instruction-submitter");
        instruction.MarkOutcomeUnknown("TIMEOUT", Builders.Now, Builders.Now, "instruction-submitter");
        instruction.MarkSucceeded("PAY-889", Builders.Now, "instruction-reconciler");
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        db.PaymentInstructions.Add(instruction);
        await db.SaveChangesAsync();

        IReadOnlyList<StatusHistoryEntry>? history = await new PaymentInstructionReadStore(db).GetHistoryAsync(instruction.Id, CancellationToken.None);

        Assert.NotNull(history);
        Assert.Equal(["Pending", "Submitting", "Unknown", "Succeeded"], history.Select(h => h.ToStatus));
        Assert.Equal("instruction-reconciler", history[^1].Actor);
        Assert.Null(history[0].FromStatus);
    }

    [Fact]
    public async Task GetHistoryAsync_UnknownId_IsNull()
    {
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(await sql.CreateDatabaseAsync());

        Assert.Null(await new PaymentInstructionReadStore(db).GetHistoryAsync(Guid.NewGuid(), CancellationToken.None));
    }

    /// <summary>
    /// Every status is reported, even with a count of 0, so a dashboard shows "Unknown: 0" rather than nothing.
    /// </summary>
    [Fact]
    public async Task CountByStatusAsync_ReportsEveryStatusIncludingZeroes()
    {
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(await sql.CreateDatabaseAsync());
        db.PaymentInstructions.Add(Builders.Instruction());
        await db.SaveChangesAsync();

        IReadOnlyList<StatusCount> counts = await new PaymentInstructionReadStore(db).CountByStatusAsync(CancellationToken.None);

        Assert.Equal(Enum.GetValues<PaymentInstructionStatus>().Length, counts.Count);
        Assert.Equal(1, counts.Single(c => c.Status == "Pending").Count);
        Assert.Equal(0, counts.Single(c => c.Status == "Unknown").Count);
    }

    [Fact]
    public async Task GetAsync_ExistingInstruction_ProjectsTheView()
    {
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(await sql.CreateDatabaseAsync());
        PaymentInstruction instruction = Builders.Instruction();
        db.PaymentInstructions.Add(instruction);
        await db.SaveChangesAsync();

        PaymentInstructionView? view = await new PaymentInstructionReadStore(db).GetAsync(instruction.Id, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal("P-12345", view.Reference);
        Assert.Equal("MONTHLY", view.Frequency);
        Assert.Equal("Pending", view.Status);
    }
}
