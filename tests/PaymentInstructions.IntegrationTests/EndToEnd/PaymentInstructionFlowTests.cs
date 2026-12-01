using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Application.Events.Models;
using PaymentInstructions.Application.Handlers.Kafka.Consumers;
using PaymentInstructions.Application.Handlers.Models;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.EndToEnd;

/// <summary>
/// The case-study scenario, end to end: SQL Server, the real handlers, and the real mock Payment Service.
/// </summary>
[Collection(EndToEndTestGroup.Name)]
public sealed class PaymentInstructionFlowTests(SqlServerContainerFixture sql)
{
    private const string Topic = "annuities.activated.v1";

    [Fact]
    public async Task P12345_ProcessedButTimedOut_IsCheckedNotResentAndEndsSucceededWithExactlyOnePayment()
    {
        await using MockPaymentServiceHost mock = new(timeoutDelay: TimeSpan.FromSeconds(3));
        await using EndToEndHost host = new(await sql.CreateDatabaseAsync(), mock.Server.CreateHandler());
        HttpClient admin = mock.CreateClient();
        await admin.PostAsJsonAsync("/admin/behaviour", new { mode = "process-then-timeout", count = 1 });

        await ConsumeAsync(host, offset: 0, Activation());
        await RunAsync<CreateInstructionFromInboxHandler>(host, h => h.CreateInstructionsFromInboxAsync(CancellationToken.None));
        await RunAsync<SubmitDueInstructionsHandler>(host, h => h.SubmitPendingInstructionsAsync(CancellationToken.None));
        PaymentInstructionView afterTimeout = await SingleInstructionAsync(host);

        await Task.Delay(TimeSpan.FromMilliseconds(100));
        await RunAsync<ReconcileInstructionsHandler>(host, h => h.ReconcileUnknownInstructionsAsync(CancellationToken.None));
        await RunAsync<SubmitDueInstructionsHandler>(host, h => h.SubmitPendingInstructionsAsync(CancellationToken.None));
        PaymentInstructionView final = await SingleInstructionAsync(host);
        IReadOnlyList<StatusHistoryEntry> history = await HistoryAsync(host, final.Id);
        await RunAsync<PublishOutboxHandler>(host, h => h.PublishUnsentEventsAsync(CancellationToken.None));

        Assert.Equal("P-12345", final.Reference);
        Assert.Equal("Unknown", afterTimeout.Status);
        Assert.Equal("Succeeded", final.Status);
        Assert.Equal(1, final.SubmissionAttempts);
        Assert.Equal(["Pending", "Submitting", "Unknown", "Succeeded"], history.Select(h => h.ToStatus));
        JsonElement payment = Assert.Single(await admin.GetFromJsonAsync<JsonElement[]>("/admin/payments") ?? []);
        Assert.Equal("P-12345", payment.GetProperty("reference").GetString());
        Assert.Equal(1, payment.GetProperty("executions").GetInt32());
        Assert.Equal(1, payment.GetProperty("requestsReceived").GetInt32());
        Assert.Equal([1, 2, 3, 4], host.Publisher.Published.Select(e => JsonElement.Parse(e.Payload).GetProperty("statusVersion").GetInt32()));
    }

    [Fact]
    public async Task SameActivationConsumedTwice_CreatesOneInstruction()
    {
        await using MockPaymentServiceHost mock = new(timeoutDelay: TimeSpan.FromSeconds(1));
        await using EndToEndHost host = new(await sql.CreateDatabaseAsync(), mock.Server.CreateHandler());
        string activation = Activation();

        StoreActivationResult first = await ConsumeAsync(host, offset: 0, activation);
        StoreActivationResult redelivered = await ConsumeAsync(host, offset: 0, activation);
        StoreActivationResult republished = await ConsumeAsync(host, offset: 1, activation);
        await RunAsync<CreateInstructionFromInboxHandler>(host, h => h.CreateInstructionsFromInboxAsync(CancellationToken.None));

        Assert.Equal(StoreActivationResult.Saved, first);
        Assert.Equal(StoreActivationResult.Duplicate, redelivered);
        Assert.Equal(StoreActivationResult.Duplicate, republished);
        Assert.Equal("Pending", (await SingleInstructionAsync(host)).Status);
    }

    [Fact]
    public async Task TimedOutAndNeverReceived_IsResentWithTheSameReferenceAndPaidOnce()
    {
        await using MockPaymentServiceHost mock = new(timeoutDelay: TimeSpan.FromSeconds(2));
        await using EndToEndHost host = new(await sql.CreateDatabaseAsync(), mock.Server.CreateHandler());
        HttpClient admin = mock.CreateClient();
        await admin.PostAsJsonAsync("/admin/behaviour", new { mode = "slow", count = 1 });

        await ConsumeAsync(host, offset: 0, Activation());
        await RunAsync<CreateInstructionFromInboxHandler>(host, h => h.CreateInstructionsFromInboxAsync(CancellationToken.None));
        await RunAsync<SubmitDueInstructionsHandler>(host, h => h.SubmitPendingInstructionsAsync(CancellationToken.None));
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        await RunAsync<ReconcileInstructionsHandler>(host, h => h.ReconcileUnknownInstructionsAsync(CancellationToken.None));
        PaymentInstructionView afterCheck = await SingleInstructionAsync(host);
        await RunAsync<SubmitDueInstructionsHandler>(host, h => h.SubmitPendingInstructionsAsync(CancellationToken.None));
        PaymentInstructionView final = await SingleInstructionAsync(host);

        Assert.Equal("Pending", afterCheck.Status);
        Assert.Equal("Succeeded", final.Status);
        Assert.Equal(2, final.SubmissionAttempts);
        JsonElement payment = Assert.Single(await admin.GetFromJsonAsync<JsonElement[]>("/admin/payments") ?? []);
        Assert.Equal(final.Reference, payment.GetProperty("reference").GetString());
        Assert.Equal(1, payment.GetProperty("executions").GetInt32());
    }

    [Fact]
    public async Task PaymentServiceAlwaysUnavailable_StopsAtTheLimitInManualReview()
    {
        await using MockPaymentServiceHost mock = new(timeoutDelay: TimeSpan.FromSeconds(1));
        await using EndToEndHost host = new(
            await sql.CreateDatabaseAsync(),
            mock.Server.CreateHandler(),
            new Dictionary<string, string?> { ["Processing:MaxSubmissionAttempts"] = "3" });
        HttpClient admin = mock.CreateClient();
        await admin.PostAsJsonAsync("/admin/behaviour", new { mode = "unavailable", count = 10 });

        await ConsumeAsync(host, offset: 0, Activation());
        await RunAsync<CreateInstructionFromInboxHandler>(host, h => h.CreateInstructionsFromInboxAsync(CancellationToken.None));
        for (int run = 0; run < 6; run++)
        {
            await RunAsync<SubmitDueInstructionsHandler>(host, h => h.SubmitPendingInstructionsAsync(CancellationToken.None));
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }

        PaymentInstructionView final = await SingleInstructionAsync(host);
        Assert.Equal("ManualReview", final.Status);
        Assert.Equal(3, final.SubmissionAttempts);
        JsonElement attempts = Assert.Single(await admin.GetFromJsonAsync<JsonElement[]>("/admin/payments") ?? []);
        Assert.Equal(3, attempts.GetProperty("requestsReceived").GetInt32());
        Assert.Equal(0, attempts.GetProperty("executions").GetInt32());
    }

    [Fact]
    public async Task SuspendedAnnuity_IsRejectedAndTheRejectionIsPublished()
    {
        await using MockPaymentServiceHost mock = new(timeoutDelay: TimeSpan.FromSeconds(1));
        await using EndToEndHost host = new(await sql.CreateDatabaseAsync(), mock.Server.CreateHandler());

        await ConsumeAsync(host, offset: 0, Activation(annuityId: "ANN-200001"));
        await RunAsync<CreateInstructionFromInboxHandler>(host, h => h.CreateInstructionsFromInboxAsync(CancellationToken.None));
        await RunAsync<PublishOutboxHandler>(host, h => h.PublishUnsentEventsAsync(CancellationToken.None));

        OutboxEnvelope rejection = Assert.Single(host.Publisher.Published);
        Assert.Equal("annuities.payment-instruction-rejections.v1", rejection.Topic);
        Assert.Contains("NotEligible", rejection.Payload, StringComparison.Ordinal);

        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        PaymentInstructionsDbContext db = scope.ServiceProvider.GetRequiredService<PaymentInstructionsDbContext>();
        Assert.Equal(0, await db.InboxMessages.CountAsync());
        RejectedInboxMessage rejected = await db.RejectedInboxMessages.SingleAsync();
        Assert.Equal(InboxRejectionReason.NotEligible, rejected.Reason);
        Assert.Equal("ANN-200001", rejected.AnnuityId);
    }

    private static string Activation(string annuityId = "ANN-100245") => JsonSerializer.Serialize(new
    {
        eventId = Guid.NewGuid(),
        eventType = "AnnuityActivated",
        schemaVersion = 1,
        occurredAt = DateTime.UtcNow,
        annuityId,
        clientId = "C-78456",
        paymentAmount = 18500.00m,
        paymentFrequency = "MONTHLY",
        paymentDay = 25,
        bankAccountId = "BA-4598",
    });

    private static async Task<StoreActivationResult> ConsumeAsync(EndToEndHost host, long offset, string payload)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AnnuityActivatedHandler>().SaveToInboxAsync(
            new ConsumedMessage { Topic = Topic, Partition = 0, Offset = offset, Payload = payload, TraceParent = null },
            CancellationToken.None);
    }

    private static async Task RunAsync<THandler>(EndToEndHost host, Func<THandler, Task> step)
        where THandler : notnull
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        await step(scope.ServiceProvider.GetRequiredService<THandler>());
    }

    private static async Task<PaymentInstructionView> SingleInstructionAsync(EndToEndHost host)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        IReadOnlyList<PaymentInstructionView> views = await scope.ServiceProvider.GetRequiredService<IPaymentInstructionReadStore>()
            .ListByAnnuityAsync("ANN-100245", 10, CancellationToken.None);
        return Assert.Single(views);
    }

    private static async Task<IReadOnlyList<StatusHistoryEntry>> HistoryAsync(EndToEndHost host, Guid id)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IPaymentInstructionReadStore>().GetHistoryAsync(id, CancellationToken.None) ?? [];
    }
}
