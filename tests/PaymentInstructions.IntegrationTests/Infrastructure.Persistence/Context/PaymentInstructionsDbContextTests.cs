using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Lookups;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.Infrastructure.Persistence.Context;

[Collection(SqlServerTestGroup.Name)]
public sealed class PaymentInstructionsDbContextTests(SqlServerFixture sql)
{
    [Fact]
    public async Task SaveChangesAsync_NewInstruction_WritesAuditRowAndStatusEventInTheSameSave()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        PaymentInstruction instruction = Builders.Instruction();

        await using (PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString))
        {
            db.PaymentInstructions.Add(instruction);
            await db.SaveChangesAsync();
        }

        await using PaymentInstructionsDbContext check = SqlServerFixture.CreateContext(connectionString);
        PaymentInstructionAudit audit = await check.Audit.SingleAsync();
        OutboxMessage outbox = await check.OutboxMessages.SingleAsync();
        Assert.Equal(PaymentInstructionStatus.Pending, audit.ToStatus);
        Assert.Null(audit.FromStatus);
        Assert.Equal("annuities.payment-instruction-status.v1", outbox.Topic);
        Assert.Equal(instruction.Id.ToString(), outbox.MessageKey);
        using JsonDocument payload = JsonDocument.Parse(outbox.Payload);
        Assert.Equal("P-12345", payload.RootElement.GetProperty("reference").GetString());
        Assert.Equal("Pending", payload.RootElement.GetProperty("status").GetString());
        Assert.Equal(1, payload.RootElement.GetProperty("statusVersion").GetInt32());
        Assert.False(payload.RootElement.TryGetProperty("bankAccountId", out _));
        Assert.Empty(instruction.RecordedTransitions);
    }

    [Fact]
    public async Task SaveChangesAsync_SeveralTransitions_WritesOneAuditRowAndOneEventEach()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        PaymentInstruction instruction = Builders.Instruction();
        instruction.ClaimForSubmission(Builders.Now, TimeSpan.FromSeconds(30), "test");
        instruction.MarkOutcomeUnknown("TIMEOUT", Builders.Now, Builders.Now, "test");

        await using (PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString))
        {
            db.PaymentInstructions.Add(instruction);
            await db.SaveChangesAsync();
        }

        await using PaymentInstructionsDbContext check = SqlServerFixture.CreateContext(connectionString);
        Assert.Equal([1, 2, 3], await check.Audit.OrderBy(a => a.Id).Select(a => a.StatusVersion).ToListAsync());
        Assert.Equal(3, await check.OutboxMessages.CountAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_InsideATrace_StampsTheAuditRowAndTheEventWithIt()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        using ActivitySource source = new(nameof(SaveChangesAsync_InsideATrace_StampsTheAuditRowAndTheEventWithIt));
        using ActivityListener listener = new()
        {
            ShouldListenTo = s => s == source,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);

        string expectedTraceParent;
        string expectedTraceId;
        using (Activity activity = source.StartActivity("save")!)
        {
            expectedTraceParent = activity.Id!;
            expectedTraceId = activity.TraceId.ToHexString();
            await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
            db.PaymentInstructions.Add(Builders.Instruction());
            await db.SaveChangesAsync();
        }

        await using PaymentInstructionsDbContext check = SqlServerFixture.CreateContext(connectionString);
        Assert.Equal(expectedTraceId, (await check.Audit.SingleAsync()).TraceId);
        Assert.Equal(expectedTraceParent, (await check.OutboxMessages.SingleAsync()).TraceParent);
    }

    [Fact]
    public async Task SaveChangesAsync_InconclusiveStatusCheck_WritesACheckRowButNoAuditRowOrEvent()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        PaymentInstruction instruction = Builders.Instruction();
        instruction.ClaimForSubmission(Builders.Now, TimeSpan.FromSeconds(30), "test");
        instruction.MarkOutcomeUnknown("TIMEOUT", Builders.Now, Builders.Now, "test");
        await using (PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString))
        {
            db.PaymentInstructions.Add(instruction);
            await db.SaveChangesAsync();
            instruction.MarkReconciliationInconclusive("HTTP_503", Builders.Now, Builders.Now, 10, "instruction-reconciler");
            await db.SaveChangesAsync();
        }

        await using PaymentInstructionsDbContext check = SqlServerFixture.CreateContext(connectionString);
        PaymentInstructionStatusCheck statusCheck = await check.StatusChecks.SingleAsync();
        Assert.Equal(instruction.Id, statusCheck.PaymentInstructionId);
        Assert.Equal(1, statusCheck.Attempt);
        Assert.Equal("HTTP_503", statusCheck.OutcomeCode);
        Assert.Equal("instruction-reconciler", statusCheck.Actor);
        Assert.Equal(3, await check.Audit.CountAsync());
        Assert.Equal(3, await check.OutboxMessages.CountAsync());
        Assert.Empty(instruction.RecordedChecks);
    }

    [Fact]
    public async Task SaveChangesAsync_MessageMovedToRejected_WritesARejectionEvent()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        InboxMessage message = Builders.Inbox(1);
        await using (PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString))
        {
            db.InboxMessages.Add(message);
            await db.SaveChangesAsync();
            db.RejectedInboxMessages.Add(message.Reject(InboxRejectionReason.NotEligible, "Annuity is suspended.", "ANN-200001", Builders.Now));
            db.InboxMessages.Remove(message);
            await db.SaveChangesAsync();
        }

        await using PaymentInstructionsDbContext check = SqlServerFixture.CreateContext(connectionString);
        OutboxMessage outbox = await check.OutboxMessages.SingleAsync();
        Assert.Equal("annuities.payment-instruction-rejections.v1", outbox.Topic);
        Assert.Equal("ANN-200001", outbox.MessageKey);
        Assert.Contains("NotEligible", outbox.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveChangesAsync_SecondActiveInstructionForTheSameAnnuity_IsRefusedByTheDatabase()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        db.PaymentInstructions.Add(Builders.Instruction(reference: "P-1"));
        await db.SaveChangesAsync();

        db.PaymentInstructions.Add(Builders.Instruction(reference: "P-2"));

        await Assert.ThrowsAsync<DuplicateKeyException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_PreviousInstructionFailed_AllowsANewOneForTheSameAnnuity()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        PaymentInstruction first = Builders.Instruction(reference: "P-1");
        first.ClaimForSubmission(Builders.Now, TimeSpan.FromSeconds(30), "test");
        first.MarkFailed("INVALID_BANK_ACCOUNT", Builders.Now, "test");
        db.PaymentInstructions.Add(first);
        await db.SaveChangesAsync();

        db.PaymentInstructions.Add(Builders.Instruction(reference: "P-2"));
        await db.SaveChangesAsync();

        Assert.Equal(2, await db.PaymentInstructions.CountAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_TwoWorkersUpdateTheSameRow_SecondIsRefusedByRowVersion()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        PaymentInstruction instruction = Builders.Instruction();
        await using (PaymentInstructionsDbContext seed = SqlServerFixture.CreateContext(connectionString))
        {
            seed.PaymentInstructions.Add(instruction);
            await seed.SaveChangesAsync();
        }

        await using PaymentInstructionsDbContext first = SqlServerFixture.CreateContext(connectionString);
        await using PaymentInstructionsDbContext second = SqlServerFixture.CreateContext(connectionString);
        PaymentInstruction a = await first.PaymentInstructions.SingleAsync();
        PaymentInstruction b = await second.PaymentInstructions.SingleAsync();
        a.ClaimForSubmission(Builders.Now, TimeSpan.FromSeconds(30), "worker-a");
        b.ClaimForSubmission(Builders.Now, TimeSpan.FromSeconds(30), "worker-b");
        await first.SaveChangesAsync();

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task Migrations_StatusLookupTables_MatchTheEnumValues()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);

        List<(byte Id, string Name)> instructionStatuses = [.. (await db.Set<PaymentInstructionStatusLookup>().AsNoTracking().ToListAsync()).Select(s => ((byte)s.Id, s.Name))];
        List<(byte Id, string Name)> inboxStatuses = [.. (await db.Set<InboxMessageStatusLookup>().AsNoTracking().ToListAsync()).Select(s => ((byte)s.Id, s.Name))];

        Assert.Equal(Enum.GetValues<PaymentInstructionStatus>().Select(s => ((byte)s, s.ToString())).OrderBy(x => x.Item1), instructionStatuses.OrderBy(x => x.Id));
        Assert.Equal(Enum.GetValues<InboxMessageStatus>().Select(s => ((byte)s, s.ToString())).OrderBy(x => x.Item1), inboxStatuses.OrderBy(x => x.Id));
    }

    [Fact]
    public async Task Migrations_Model_HasNoPendingChanges()
    {
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(await sql.CreateDatabaseAsync());

        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Views_ShowStatusNamesForSsms()
    {
        string connectionString = await sql.CreateDatabaseAsync();
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(connectionString);
        db.PaymentInstructions.Add(Builders.Instruction());
        await db.SaveChangesAsync();

        List<string> statuses = await db.Database.SqlQueryRaw<string>("SELECT [Status] AS [Value] FROM [dbo].[vw_PaymentInstruction]").ToListAsync();
        List<string> audit = await db.Database.SqlQueryRaw<string>("SELECT [ToStatus] AS [Value] FROM [dbo].[vw_PaymentInstructionAudit]").ToListAsync();

        List<int> checks = await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM [dbo].[vw_PaymentInstructionStatusCheck]").ToListAsync();

        Assert.Equal(["Pending"], statuses);
        Assert.Equal(["Pending"], audit);
        Assert.Equal([0], checks);
    }
}
