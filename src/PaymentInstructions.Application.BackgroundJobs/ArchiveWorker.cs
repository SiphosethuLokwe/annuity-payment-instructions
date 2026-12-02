using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.Application.BackgroundJobs;

/// <summary>Checks every minute and runs the archive once a day, off-peak.</summary>
/// <remarks>
/// Job 6. The real work is in <see cref="ArchiveFinishedMessagesHandler"/>. The last run date is kept in memory
/// only, so after a restart the archive may run a second time that day, which is harmless: it only moves rows that
/// are already past their retention.
/// </remarks>
internal sealed class ArchiveWorker(IServiceScopeFactory scopeFactory, IPaymentInstructionMetrics metrics, TimeProvider timeProvider, ILogger<ArchiveWorker> logger)
    : PollingWorker(scopeFactory, metrics, timeProvider, logger)
{
    /// <summary>The UTC day the archive last ran in this process; null until it has run once.</summary>
    private DateOnly? _lastRunDate;

    protected override string WorkerName => WorkerNames.ArchiveJob;

    /// <summary>How often to check whether the archive is due (<c>Workers:ArchiveCheckInterval</c>, default 1 minute).</summary>
    protected override TimeSpan Interval(IServiceProvider services) =>
        services.GetRequiredService<IOptions<WorkerOptions>>().Value.ArchiveCheckInterval;

    /// <summary>
    /// Runs the archive if it is due today, and returns how many inbox and outbox rows were moved (0 if not due).
    /// </summary>
    protected override async Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        DateTime nowUtc = Clock.GetUtcNow().UtcDateTime;
        int runAtHour = services.GetRequiredService<IOptions<ArchiveOptions>>().Value.RunAtHourUtc;
        if (!ArchiveSchedule.IsDue(nowUtc, _lastRunDate, runAtHour))
        {
            return 0;
        }

        ArchiveRunResult result = await services.GetRequiredService<ArchiveFinishedMessagesHandler>().ArchiveFinishedMessagesAsync(cancellationToken);
        _lastRunDate = DateOnly.FromDateTime(nowUtc);
        return result.InboxRows + result.OutboxRows;
    }
}
