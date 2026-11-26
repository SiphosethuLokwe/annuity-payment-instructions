using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.Repository;

namespace PaymentInstructions.Application.Service.Handlers;

/// <summary>
/// Moves finished inbox and outbox rows past their retention into the archive schema, in small batches.
/// Unfinished rows are never touched (the store's SQL only selects Processed/Rejected and published rows).
/// </summary>
public sealed class ArchiveFinishedMessagesHandler(
    IArchiveStore store,
    IOptions<ArchiveOptions> options,
    TimeProvider timeProvider,
    IPaymentInstructionMetrics metrics,
    ILogger<ArchiveFinishedMessagesHandler> logger)
{
    private readonly ArchiveOptions _options = options.Value;

    public async Task<ArchiveRunResult> ArchiveFinishedMessagesAsync(CancellationToken cancellationToken)
    {
        if (!_options.InboxRetentionIsSafe)
        {
            throw new InvalidOperationException(
                $"Inbox retention ({_options.InboxRetention}) must be longer than the activation topic retention ({_options.ActivationTopicRetention}), or a redelivered message could create a duplicate.");
        }

        DateTime nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        logger.LogInformation("Archive run started");

        int inboxRows = await MoveInBatchesAsync(
            (cutOff, batch, ct) => store.ArchiveInboxBatchAsync(cutOff, batch, ct),
            nowUtc - _options.InboxRetention,
            cancellationToken);
        metrics.RecordArchived(MetricOutcomes.TableInbox, inboxRows);

        int rejectedRows = await MoveInBatchesAsync(
            (cutOff, batch, ct) => store.ArchiveRejectedBatchAsync(cutOff, batch, ct),
            nowUtc - _options.InboxRetention,
            cancellationToken);
        metrics.RecordArchived(MetricOutcomes.TableRejectedInbox, rejectedRows);

        int outboxRows = await MoveInBatchesAsync(
            (cutOff, batch, ct) => store.ArchiveOutboxBatchAsync(cutOff, batch, ct),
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
