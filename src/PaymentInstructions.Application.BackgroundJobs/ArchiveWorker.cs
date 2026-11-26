using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.Application.BackgroundJobs;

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

        ArchiveRunResult result = await services.GetRequiredService<ArchiveFinishedMessagesHandler>().ArchiveFinishedMessagesAsync(cancellationToken);
        _lastRunDate = DateOnly.FromDateTime(nowUtc);
        return result.InboxRows + result.OutboxRows;
    }
}
