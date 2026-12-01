using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.Repository;

namespace PaymentInstructions.Application.BackgroundJobs;

/// <summary>Feeds instructions_by_status and oldest_unknown_age_seconds, which the ManualReview and stuck-Unknown alerts use.</summary>
/// <remarks>
/// Runs every <c>Workers:StatusGaugeInterval</c> (default 15 s). Without it Prometheus would only see events
/// (counters), not how many instructions are sitting in each status right now.
/// </remarks>
internal sealed class StatusGaugeWorker(IServiceScopeFactory scopeFactory, IPaymentInstructionMetrics metrics, TimeProvider timeProvider, ILogger<StatusGaugeWorker> logger)
    : PollingWorker(scopeFactory, metrics, timeProvider, logger)
{
    private const string Name = "status-gauges";

    protected override string WorkerName => Name;

    /// <summary>How often the gauges are refreshed (<c>Workers:StatusGaugeInterval</c>).</summary>
    protected override TimeSpan Interval(IServiceProvider services) =>
        services.GetRequiredService<IOptions<WorkerOptions>>().Value.StatusGaugeInterval;

    /// <summary>
    /// Counts instructions per status and works out how long the oldest Unknown one has been waiting (0 if none),
    /// then sets both gauges. Read-only: it changes no data.
    /// </summary>
    protected override async Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        IPaymentInstructionReadStore store = services.GetRequiredService<IPaymentInstructionReadStore>();

        IReadOnlyList<StatusCount> counts = await store.CountByStatusAsync(cancellationToken);
        foreach (StatusCount count in counts)
        {
            Metrics.SetInstructionsByStatus(count.Status, count.Count);
        }

        DateTime? oldestUnknown = await store.GetOldestUnknownSinceAsync(cancellationToken);
        Metrics.SetOldestUnknownAge(oldestUnknown is { } since ? Math.Max(0, (Clock.GetUtcNow().UtcDateTime - since).TotalSeconds) : 0);

        return counts.Count;
    }
}
