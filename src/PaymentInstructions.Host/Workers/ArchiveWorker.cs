using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Abstractions;
using PaymentInstructions.Application.Archiving;
using PaymentInstructions.Application.Options;

namespace PaymentInstructions.Host.Workers;

/// <summary>Checks every minute and runs the archive once a day, off-peak.</summary>
internal sealed class ArchiveWorker(IServiceScopeFactory scopeFactory, IPaymentInstructionMetrics metrics, TimeProvider timeProvider, ILogger<ArchiveWorker> logger)
    : PollingWorker(scopeFactory, metrics, timeProvider, logger)
{
    private DateOnly? _lastRunDate;

    protected override string WorkerName => WorkerNames.ArchiveJob;

    protected override TimeSpan Interval(IServiceProvider services) =>
        services.GetRequiredService<IOptions<WorkerOptions>>().Value.ArchiveCheckInterval;

    protected override async Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        DateTime nowUtc = Clock.GetUtcNow().UtcDateTime;
        int runAtHour = services.GetRequiredService<IOptions<ArchiveOptions>>().Value.RunAtHourUtc;
        if (!ArchiveSchedule.IsDue(nowUtc, _lastRunDate, runAtHour))
        {
            return 0;
        }

        ArchiveRunResult result = await services.GetRequiredService<ArchiveFinishedMessagesHandler>().ArchiveAsync(cancellationToken);
        _lastRunDate = DateOnly.FromDateTime(nowUtc);
        return result.InboxRows + result.OutboxRows;
    }
}
