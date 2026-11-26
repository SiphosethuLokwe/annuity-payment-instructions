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

public sealed class StoreActivationMessageHandlerTests
{
    private readonly FakeInboxRepository _inbox = new();
    private readonly FakeMetrics _metrics = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly AnnuityActivatedHandler _handler;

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

    [Fact]
    public async Task HandleAsync_KafkaRedeliversAMalformedMessage_SavesOnce()
    {
        await _handler.SaveToInboxAsync(Message(7, "{broken"), CancellationToken.None);

        StoreActivationResult result = await _handler.SaveToInboxAsync(Message(7, "{broken"), CancellationToken.None);

        Assert.Equal(StoreActivationResult.Duplicate, result);
        InboxMessage saved = Assert.Single(_inbox.Messages);
        Assert.Null(saved.EventId);
    }

    [Fact]
    public async Task SaveToInboxAsync_EventWasAlreadyRejectedAndMovedOut_ReportsDuplicate()
    {
        string payload = TestData.Json(TestData.ValidActivation());
        InboxMessage original = InboxMessage.Receive(TestData.EventId, "annuities.activated.v1", 0, 42, payload, TestData.Now);
        original.Reject(InboxRejectionReason.NotEligible, "Annuity is suspended.", "ANN-100245", TestData.Now);
        _inbox.Rejected.Add(RejectedInboxMessage.From(original));

        StoreActivationResult result = await _handler.SaveToInboxAsync(Message(43, payload), CancellationToken.None);

        Assert.Equal(StoreActivationResult.Duplicate, result);
        Assert.Empty(_inbox.Messages);
    }

    private static ConsumedMessage Message(long offset, string payload) => new()
    {
        Topic = "annuities.activated.v1",
        Partition = 0,
        Offset = offset,
        Payload = payload,
    };
}
