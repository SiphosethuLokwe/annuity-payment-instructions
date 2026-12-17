using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.UnitOfWork;

namespace PaymentInstructions.Application.Service.Handlers;

/// <summary>
/// Moves finished inbox and outbox rows past their retention into the archive schema, in small batches.
/// Unfinished rows are never touched (the store's SQL only selects Processed/Rejected and published rows).
/// </summary>
/// <remarks>
/// Job 6, run once a day by <c>ArchiveWorker</c>. Keeps the live tables small so the jobs' queries stay fast, while
/// keeping the history in the archive schema.
/// </remarks>
public sealed class ArchiveFinishedMessagesHandler(
    IUnitOfWorkFactory<IPaymentInstructionsUnitOfWork> unitOfWorkFactory,
    IOptions<ArchiveOptions> options,
    TimeProvider timeProvider,
    IPaymentInstructionMetrics metrics,
    ILogger<ArchiveFinishedMessagesHandler> logger)
{
    private readonly ArchiveOptions _options = options.Value;

    /// <summary>
    /// Archives the inbox, the rejected inbox and the outbox, each in batches, and returns how many rows moved.
    /// </summary>
    /// <remarks>
    /// Refuses to run if inbox retention isn't longer than Kafka's retention for the activation topic: otherwise a
    /// redelivered old message could find no inbox row, look new and create a second instruction. (Startup checks the
    /// same rule.)
    /// </remarks>
    public async Task<ArchiveRunResult> ArchiveFinishedMessagesAsync(CancellationToken cancellationToken)
    {
        if (!_options.InboxRetentionIsSafe)
        {
            throw new InvalidOperationException(
                $"Inbox retention ({_options.InboxRetention}) must be longer than the activation topic retention ({_options.ActivationTopicRetention}), or a redelivered message could create a duplicate.");
        }

        using IPaymentInstructionsUnitOfWork unitOfWork = unitOfWorkFactory.Create();
        DateTime nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        logger.LogInformation("Archive run started");

        int inboxRows = await MoveInBatchesAsync(
            (cutOff, batch, ct) => unitOfWork.ArchiveStore.ArchiveInboxBatchAsync(cutOff, batch, ct),
            nowUtc - _options.InboxRetention,
            cancellationToken);
        metrics.RecordArchived(MetricOutcomes.TableInbox, inboxRows);

        int rejectedRows = await MoveInBatchesAsync(
            (cutOff, batch, ct) => unitOfWork.ArchiveStore.ArchiveRejectedBatchAsync(cutOff, batch, ct),
            nowUtc - _options.InboxRetention,
            cancellationToken);
        metrics.RecordArchived(MetricOutcomes.TableRejectedInbox, rejectedRows);

        int outboxRows = await MoveInBatchesAsync(
            (cutOff, batch, ct) => unitOfWork.ArchiveStore.ArchiveOutboxBatchAsync(cutOff, batch, ct),
            nowUtc - _options.OutboxRetention,
            cancellationToken);
        metrics.RecordArchived(MetricOutcomes.TableOutbox, outboxRows);

        metrics.SetArchiveLastSuccess(timeProvider.GetUtcNow().UtcDateTime);
        logger.LogInformation(
            "Archive run finished: {InboxRows} inbox, {RejectedRows} rejected and {OutboxRows} outbox rows moved",
            inboxRows,
            rejectedRows,
            outboxRows);

        return new ArchiveRunResult { InboxRows = inboxRows, RejectedRows = rejectedRows, OutboxRows = outboxRows };
    }

    /// <summary>
    /// Calls <paramref name="moveBatch"/> repeatedly until a batch comes back short (nothing left) or
    /// <c>MaxBatchesPerRun</c> is reached. Small batches keep each transaction and its locks short.
    /// </summary>
    private async Task<int> MoveInBatchesAsync(Func<DateTime, int, CancellationToken, Task<int>> moveBatch, DateTime olderThanUtc, CancellationToken cancellationToken)
    {
        int total = 0;
        for (int batch = 0; batch < _options.MaxBatchesPerRun; batch++)
        {
            int moved = await moveBatch(olderThanUtc, _options.BatchSize, cancellationToken);
            total += moved;
            if (moved < _options.BatchSize)
            {
                break;
            }
        }

        return total;
    }
}
