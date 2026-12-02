using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using PaymentInstructions.Application.Events.Models;
using PaymentInstructions.Application.Handlers.Kafka.Consumers;
using PaymentInstructions.Application.Handlers.Models;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Application.Handlers.Kafka.Consumers;

/// <summary>
/// Unit tests for <c>AnnuityActivatedHandler</c>, the Kafka consumer step that saves each activation message to the
/// inbox, untouched, before Kafka is told it was consumed.
/// </summary>
/// <remarks>
/// Duplicates (the same event published twice, a Kafka redelivery, or an event already rejected and moved out of the
/// inbox) are recognised and reported as Duplicate instead of being saved again.
/// </remarks>
public sealed class StoreActivationMessageHandlerTests
{
    private readonly FakeInboxRepository _inbox = new();
    private readonly FakeMetrics _metrics = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly AnnuityActivatedHandler _handler;

    /// <summary>
    /// Wires the handler to in-memory fakes and a fixed clock.
    /// </summary>
    public StoreActivationMessageHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(new FakePaymentInstructionRepository(), _inbox);
        _handler = new AnnuityActivatedHandler(_inbox, _unitOfWork, new FakeTimeProvider(TestData.Now), _metrics, NullLogger<AnnuityActivatedHandler>.Instance);
    }

    [Fact]
    public async Task SaveToInboxAsync_NewMessage_IsSavedThroughTheUnitOfWork()
    {
        await _handler.SaveToInboxAsync(Message(42, TestData.Json(TestData.ValidActivation())), CancellationToken.None);

        Assert.Equal(1, _unitOfWork.SaveCount);
        Assert.Empty(_inbox.Pending);
    }

    [Fact]
    public async Task SaveToInboxAsync_MessageCarriesATraceParent_KeepsItOnTheInboxRow()
    {
        const string traceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

        await _handler.SaveToInboxAsync(Message(42, TestData.Json(TestData.ValidActivation()), traceParent), CancellationToken.None);

        Assert.Equal(traceParent, Assert.Single(_inbox.Messages).TraceParent);
    }

    /// <summary>
    /// If the database's unique index refuses the row (a duplicate that raced past the checks), the handler throws
    /// away its pending change and reports Duplicate rather than failing the consumer.
    /// </summary>
    [Fact]
    public async Task SaveToInboxAsync_UniqueIndexRefusesTheMessage_DiscardsItAndReportsDuplicate()
    {
        string payload = TestData.Json(TestData.ValidActivation());
        await _handler.SaveToInboxAsync(Message(42, payload), CancellationToken.None);

        StoreActivationResult result = await _handler.SaveToInboxAsync(Message(42, payload), CancellationToken.None);

        Assert.Equal(StoreActivationResult.Duplicate, result);
        Assert.Equal(1, _unitOfWork.DiscardCount);
        Assert.Single(_inbox.Messages);
    }

    [Fact]
    public async Task HandleAsync_NewMessage_SavesTheFullPayloadAsReceived()
    {
        string payload = TestData.Json(TestData.ValidActivation());

        StoreActivationResult result = await _handler.SaveToInboxAsync(Message(42, payload), CancellationToken.None);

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
        await _handler.SaveToInboxAsync(Message(42, payload), CancellationToken.None);

        StoreActivationResult result = await _handler.SaveToInboxAsync(Message(43, payload), CancellationToken.None);

        Assert.Equal(StoreActivationResult.Duplicate, result);
        Assert.Single(_inbox.Messages);
        Assert.Equal(1, _metrics.Count($"inbox_received:{MetricOutcomes.Duplicate}"));
    }

    /// <summary>
    /// Even a broken message with no event id is recognised on redelivery by its Kafka position (topic, partition,
    /// offset).
    /// </summary>
    [Fact]
    public async Task HandleAsync_KafkaRedeliversAMalformedMessage_SavesOnce()
    {
        await _handler.SaveToInboxAsync(Message(7, "{broken"), CancellationToken.None);

        StoreActivationResult result = await _handler.SaveToInboxAsync(Message(7, "{broken"), CancellationToken.None);

        Assert.Equal(StoreActivationResult.Duplicate, result);
        InboxMessage saved = Assert.Single(_inbox.Messages);
        Assert.Null(saved.EventId);
    }

    /// <summary>
    /// A rejected message no longer sits in the inbox, so the handler also checks the rejected table. Otherwise a
    /// republished rejected event would be processed again.
    /// </summary>
    [Fact]
    public async Task SaveToInboxAsync_EventWasAlreadyRejectedAndMovedOut_ReportsDuplicate()
    {
        string payload = TestData.Json(TestData.ValidActivation());
        InboxMessage original = InboxMessage.Receive(TestData.EventId, "annuities.activated.v1", 0, 42, payload, TestData.Now, null);
        _inbox.Rejected.Add(original.Reject(InboxRejectionReason.NotEligible, "Annuity is suspended.", "ANN-100245", TestData.Now));

        StoreActivationResult result = await _handler.SaveToInboxAsync(Message(43, payload), CancellationToken.None);

        Assert.Equal(StoreActivationResult.Duplicate, result);
        Assert.Empty(_inbox.Messages);
    }

    /// <summary>
    /// A message as it comes off the activations topic, at the given offset.
    /// </summary>
    private static ConsumedMessage Message(long offset, string payload, string? traceParent = null) => new()
    {
        Topic = "annuities.activated.v1",
        Partition = 0,
        Offset = offset,
        Payload = payload,
        TraceParent = traceParent,
    };
}
