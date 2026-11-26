using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Application.Service.Handlers;

public sealed class ArchiveFinishedMessagesHandlerTests
{
    private readonly Mock<IArchiveStore> _store = new();
    private readonly FakeMetrics _metrics = new();
    private readonly FakeTimeProvider _time = new(TestData.Now);

    [Fact]
    public async Task ArchiveAsync_SeveralBatches_LoopsUntilABatchIsShortAndCountsRows()
    {
        _store.SetupSequence(s => s.ArchiveInboxBatchAsync(It.IsAny<DateTime>(), 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(100).ReturnsAsync(100).ReturnsAsync(7);
        _store.Setup(s => s.ArchiveOutboxBatchAsync(It.IsAny<DateTime>(), 100, It.IsAny<CancellationToken>())).ReturnsAsync(3);

        ArchiveRunResult result = await Handler(new ArchiveOptions { BatchSize = 100 }).ArchiveFinishedMessagesAsync(CancellationToken.None);

        Assert.Equal(207, result.InboxRows);
        Assert.Equal(3, result.OutboxRows);
        Assert.Equal(207, _metrics.Count($"archived:{MetricOutcomes.TableInbox}"));
        Assert.Equal(TestData.Now, _metrics.ArchiveLastSuccess);
    }

    [Fact]
    public async Task ArchiveAsync_Always_UsesEachTablesRetentionAsTheCutOff()
    {
        ArchiveOptions options = new() { InboxRetention = TimeSpan.FromDays(30), OutboxRetention = TimeSpan.FromDays(7) };

        await Handler(options).ArchiveFinishedMessagesAsync(CancellationToken.None);

        _store.Verify(s => s.ArchiveInboxBatchAsync(TestData.Now.AddDays(-30), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
        _store.Verify(s => s.ArchiveOutboxBatchAsync(TestData.Now.AddDays(-7), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ArchiveFinishedMessagesAsync_RejectedMessages_AreArchivedWithTheInboxRetentionAndCounted()
    {
        _store.Setup(s => s.ArchiveRejectedBatchAsync(It.IsAny<DateTime>(), 100, It.IsAny<CancellationToken>())).ReturnsAsync(4);
        ArchiveOptions options = new() { BatchSize = 100, InboxRetention = TimeSpan.FromDays(30) };

        ArchiveRunResult result = await Handler(options).ArchiveFinishedMessagesAsync(CancellationToken.None);

        _store.Verify(s => s.ArchiveRejectedBatchAsync(TestData.Now.AddDays(-30), 100, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(4, result.RejectedRows);
        Assert.Equal(4, _metrics.Count($"archived:{MetricOutcomes.TableRejectedInbox}"));
    }

    [Fact]
    public async Task ArchiveAsync_InboxRetentionNotLongerThanTheTopicRetention_RefusesToRun()
    {
        ArchiveOptions options = new() { InboxRetention = TimeSpan.FromDays(7), ActivationTopicRetention = TimeSpan.FromDays(7) };

        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(options).ArchiveFinishedMessagesAsync(CancellationToken.None));

        _store.Verify(s => s.ArchiveInboxBatchAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ArchiveAsync_EndlessFullBatches_StopsAtTheBatchLimit()
    {
        _store.Setup(s => s.ArchiveInboxBatchAsync(It.IsAny<DateTime>(), 10, It.IsAny<CancellationToken>())).ReturnsAsync(10);

        ArchiveRunResult result = await Handler(new ArchiveOptions { BatchSize = 10, MaxBatchesPerRun = 3 }).ArchiveFinishedMessagesAsync(CancellationToken.None);

        Assert.Equal(30, result.InboxRows);
    }

    private ArchiveFinishedMessagesHandler Handler(ArchiveOptions options) =>
        new(_store.Object, Microsoft.Extensions.Options.Options.Create(options), _time, _metrics, NullLogger<ArchiveFinishedMessagesHandler>.Instance);
}
