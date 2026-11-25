using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using PaymentInstructions.Application.Abstractions;
using PaymentInstructions.Application.Activation;
using PaymentInstructions.Application.Tests.Fakes;
using PaymentInstructions.Domain.Inbox;

namespace PaymentInstructions.Application.Tests.Activation;

public sealed class StoreActivationMessageHandlerTests
{
    private readonly FakeInboxRepository _inbox = new();
    private readonly FakeMetrics _metrics = new();
    private readonly StoreActivationMessageHandler _handler;

    public StoreActivationMessageHandlerTests()
    {
        _handler = new StoreActivationMessageHandler(_inbox, new FakeTimeProvider(TestData.Now), _metrics, NullLogger<StoreActivationMessageHandler>.Instance);
    }

    [Fact]
    public async Task HandleAsync_NewMessage_SavesTheFullPayloadAsReceived()
    {
        string payload = TestData.Json(TestData.ValidActivation());

        StoreActivationResult result = await _handler.HandleAsync(Message(42, payload), CancellationToken.None);

        Assert.Equal(StoreActivationResult.Saved, result);
        InboxMessage saved = Assert.Single(_inbox.Messages);
        Assert.Equal(payload, saved.Payload);
        Assert.Equal(TestData.EventId, saved.EventId);
        Assert.Equal(InboxMessageStatus.Received, saved.Status);
        Assert.Equal(1, _metrics.Count($"inbox_received:{MetricOutcomes.Saved}"));
    }

    [Fact]
    public async Task HandleAsync_SameEventPublishedTwice_SavesOnceAndReportsDuplicate()
    {
        string payload = TestData.Json(TestData.ValidActivation());
        await _handler.HandleAsync(Message(42, payload), CancellationToken.None);

        StoreActivationResult result = await _handler.HandleAsync(Message(43, payload), CancellationToken.None);

        Assert.Equal(StoreActivationResult.Duplicate, result);
        Assert.Single(_inbox.Messages);
        Assert.Equal(1, _metrics.Count($"inbox_received:{MetricOutcomes.Duplicate}"));
    }

    [Fact]
    public async Task HandleAsync_KafkaRedeliversAMalformedMessage_SavesOnce()
    {
        await _handler.HandleAsync(Message(7, "{broken"), CancellationToken.None);

        StoreActivationResult result = await _handler.HandleAsync(Message(7, "{broken"), CancellationToken.None);

        Assert.Equal(StoreActivationResult.Duplicate, result);
        InboxMessage saved = Assert.Single(_inbox.Messages);
        Assert.Null(saved.EventId);
    }

    private static ConsumedMessage Message(long offset, string payload) => new()
    {
        Topic = "annuities.activated.v1",
        Partition = 0,
        Offset = offset,
        Payload = payload,
    };
}
