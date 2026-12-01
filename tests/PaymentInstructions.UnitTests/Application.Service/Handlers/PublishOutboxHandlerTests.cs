using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Application.Service.Handlers;

public sealed class PublishOutboxHandlerTests
{
    private readonly Mock<IOutboxStore> _store = new();
    private readonly Mock<IEventPublisher> _publisher = new();
    private readonly FakeMetrics _metrics = new();
    private readonly FakeTimeProvider _time = new(TestData.Now);
    private readonly FakeUnitOfWork _unitOfWork = new(new FakePaymentInstructionRepository(), new FakeInboxRepository());

    public PublishOutboxHandlerTests()
    {
        _store.Setup(s => s.TryTakePublisherLockAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    [Fact]
    public async Task PublishPendingAsync_AnotherReplicaIsPublishing_PublishesNothingSoOrderIsKept()
    {
        _store.Setup(s => s.TryTakePublisherLockAsync(It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _store.Setup(s => s.ReadUnpublishedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([Envelope(1)]);

        int count = await Handler().PublishUnsentEventsAsync(CancellationToken.None);

        Assert.Equal(0, count);
        _store.Verify(s => s.ReadUnpublishedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _publisher.Verify(p => p.PublishAsync(It.IsAny<OutboxEnvelope>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PublishPendingAsync_LockTaken_PublishesInsideOneTransactionThatHoldsIt()
    {
        _store.Setup(s => s.ReadUnpublishedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([Envelope(1)]);

        await Handler().PublishUnsentEventsAsync(CancellationToken.None);

        Assert.Equal(1, _unitOfWork.TransactionCount);
        _store.Verify(s => s.TryTakePublisherLockAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PublishPendingAsync_UnsentRows_PublishesOldestFirstAndMarksEachPublished()
    {
        OutboxEnvelope first = Envelope(1);
        OutboxEnvelope second = Envelope(2);
        _store.Setup(s => s.ReadUnpublishedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([first, second]);
        List<long> published = [];
        _publisher.Setup(p => p.PublishAsync(It.IsAny<OutboxEnvelope>(), It.IsAny<CancellationToken>()))
            .Callback<OutboxEnvelope, CancellationToken>((e, _) => published.Add(e.Id))
            .Returns(Task.CompletedTask);

        int count = await Handler().PublishUnsentEventsAsync(CancellationToken.None);

        Assert.Equal(2, count);
        Assert.Equal([1L, 2L], published);
        _store.Verify(s => s.MarkPublishedAsync(1, TestData.Now, It.IsAny<CancellationToken>()), Times.Once);
        _store.Verify(s => s.MarkPublishedAsync(2, TestData.Now, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(2, _metrics.Count("outbox_published"));
    }

    [Fact]
    public async Task PublishPendingAsync_PublishFails_RecordsTheErrorAndStopsSoOrderIsKept()
    {
        _store.Setup(s => s.ReadUnpublishedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([Envelope(1), Envelope(2)]);
        _publisher.Setup(p => p.PublishAsync(It.Is<OutboxEnvelope>(e => e.Id == 1), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("broker down"));

        int count = await Handler().PublishUnsentEventsAsync(CancellationToken.None);

        Assert.Equal(0, count);
        _store.Verify(s => s.RecordPublishFailureAsync(1, It.Is<string>(m => m.Contains("broker down", StringComparison.Ordinal)), It.IsAny<CancellationToken>()), Times.Once);
        _publisher.Verify(p => p.PublishAsync(It.Is<OutboxEnvelope>(e => e.Id == 2), It.IsAny<CancellationToken>()), Times.Never);
        _store.Verify(s => s.MarkPublishedAsync(It.IsAny<long>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(1, _metrics.Count("outbox_failure"));
    }

    [Fact]
    public async Task PublishPendingAsync_Always_ReportsTheAgeOfTheOldestUnsentRow()
    {
        _store.Setup(s => s.ReadUnpublishedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _store.Setup(s => s.GetOldestUnpublishedCreatedAtAsync(It.IsAny<CancellationToken>())).ReturnsAsync(TestData.Now.AddMinutes(-2));

        await Handler().PublishUnsentEventsAsync(CancellationToken.None);

        Assert.Equal(120, _metrics.OutboxOldestUnpublishedAge);
    }

    [Fact]
    public async Task PublishPendingAsync_NothingUnsent_ReportsZeroAge()
    {
        _store.Setup(s => s.ReadUnpublishedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _store.Setup(s => s.GetOldestUnpublishedCreatedAtAsync(It.IsAny<CancellationToken>())).ReturnsAsync((DateTime?)null);

        await Handler().PublishUnsentEventsAsync(CancellationToken.None);

        Assert.Equal(0, _metrics.OutboxOldestUnpublishedAge);
    }

    private PublishOutboxHandler Handler() =>
        new(_store.Object, _publisher.Object, _unitOfWork, TestData.Processing(), _time, _metrics, NullLogger<PublishOutboxHandler>.Instance);

    private static OutboxEnvelope Envelope(long id) => new()
    {
        Id = id,
        EventId = Guid.NewGuid(),
        Topic = "annuities.payment-instruction-status.v1",
        MessageKey = "instruction",
        EventType = "PaymentInstructionStatusChanged",
        Payload = "{}",
        CreatedAtUtc = TestData.Now,
        TraceParent = null,
    };
}
