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

/// <summary>
/// Unit tests for <c>ArchiveFinishedMessagesHandler</c>, the nightly job that moves finished inbox, rejected and
/// outbox rows to the archive schema in batches.
/// </summary>
public sealed class ArchiveFinishedMessagesHandlerTests
{
    private readonly Mock<IArchiveStore> _store = new();
    private readonly FakeMetrics _metrics = new();
    private readonly FakeTimeProvider _time = new(TestData.Now);

    /// <summary>
    /// Keeps moving full batches until one comes back short (meaning nothing is left), counts the rows in the metrics
    /// and records when it last succeeded.
    /// </summary>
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

    /// <summary>
    /// Safety check: inbox rows must be kept longer than Kafka keeps the activation messages. Otherwise Kafka could
    /// redeliver an old message after its inbox row was archived, and the duplicate would no longer be recognised.
    /// With a bad setting the job refuses to run.
    /// </summary>
    [Fact]
    public async Task ArchiveAsync_InboxRetentionNotLongerThanTheTopicRetention_RefusesToRun()
    {
        ArchiveOptions options = new() { InboxRetention = TimeSpan.FromDays(7), ActivationTopicRetention = TimeSpan.FromDays(7) };

        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(options).ArchiveFinishedMessagesAsync(CancellationToken.None));

        _store.Verify(s => s.ArchiveInboxBatchAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Stops after the maximum number of batches per run, so one run can't keep the tables busy for hours; the rest
    /// waits for the next night.
    /// </summary>
    [Fact]
    public async Task ArchiveAsync_EndlessFullBatches_StopsAtTheBatchLimit()
    {
        _store.Setup(s => s.ArchiveInboxBatchAsync(It.IsAny<DateTime>(), 10, It.IsAny<CancellationToken>())).ReturnsAsync(10);

        ArchiveRunResult result = await Handler(new ArchiveOptions { BatchSize = 10, MaxBatchesPerRun = 3 }).ArchiveFinishedMessagesAsync(CancellationToken.None);

        Assert.Equal(30, result.InboxRows);
    }

    /// <summary>
    /// Builds the handler with the mocked archive store, the given options and a fixed clock.
    /// </summary>
    private ArchiveFinishedMessagesHandler Handler(ArchiveOptions options) =>
        new(new FakeUnitOfWork(new FakePaymentInstructionRepository(), new FakeInboxRepository()) { ArchiveStore = _store.Object }, Microsoft.Extensions.Options.Options.Create(options), _time, _metrics, NullLogger<ArchiveFinishedMessagesHandler>.Instance);
}
