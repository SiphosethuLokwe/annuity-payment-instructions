using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.Application.BackgroundJobs;

/// <summary>
/// Runs one iteration at a time in its own DI scope (a fresh DbContext), on a fixed interval. A failed
/// iteration is logged, counted and retried on the next tick; the loop keeps running.
/// </summary>
/// <remarks>
/// The base class of every background job. Why a fresh scope per run: a DbContext is not thread-safe and keeps
/// every row it loaded in memory, so reusing one forever would grow without limit and keep stale data. Why the
/// loop catches everything: one bad run (database briefly down) must not stop the job for good.
/// </remarks>
internal abstract class PollingWorker(
    IServiceScopeFactory scopeFactory,
    IPaymentInstructionMetrics metrics,
    TimeProvider timeProvider,
    ILogger logger) : BackgroundService
{
    /// <summary>Metrics, for subclasses that record their own (for example <see cref="StatusGaugeWorker"/>).</summary>
    protected IPaymentInstructionMetrics Metrics { get; } = metrics;

    /// <summary>The clock. Injected (not <c>DateTime.UtcNow</c>) so tests can move time forward.</summary>
    protected TimeProvider Clock { get; } = timeProvider;

    /// <summary>The job's name in logs, traces and the worker-failure metric.</summary>
    protected abstract string WorkerName { get; }

    /// <summary>
    /// How long to wait between runs. Default <c>Processing:PollInterval</c> (1 s); the archive and gauge workers
    /// override it. Read on every run, so a configuration change takes effect without a restart.
    /// </summary>
    protected virtual TimeSpan Interval(IServiceProvider services) =>
        services.GetRequiredService<IOptions<ProcessingOptions>>().Value.PollInterval;

    /// <summary>
    /// One run of the job. Returns how many items were handled (for logs and the trace tag). Throwing is fine:
    /// the loop logs it and tries again next interval.
    /// </summary>
    protected abstract Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken);

    /// <summary>
    /// The loop the host starts at startup: run once, wait the interval, repeat until the app shuts down.
    /// Does nothing if <c>Workers:Enabled</c> is false (the API tests turn the jobs off).
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using (AsyncServiceScope startScope = scopeFactory.CreateAsyncScope())
        {
            WorkerOptions options = startScope.ServiceProvider.GetRequiredService<IOptions<WorkerOptions>>().Value;
            if (!options.Enabled || !options.IsSelected(WorkerName))
            {
                logger.LogInformation("{Worker} is disabled by configuration", WorkerName);
                return;
            }
        }

        logger.LogInformation("{Worker} started", WorkerName);

        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan interval;
            await using (AsyncServiceScope scope = scopeFactory.CreateAsyncScope())
            {
                interval = Interval(scope.ServiceProvider);
                // One trace span per run, so a slow or failing run shows up in Jaeger.
                using Activity? activity = WorkerTelemetry.Source.StartActivity(WorkerName);
                try
                {
                    int processed = await RunOnceAsync(scope.ServiceProvider, stoppingToken);
                    activity?.SetTag("items", processed);
                    if (processed > 0)
                    {
                        logger.LogDebug("{Worker} processed {Count} items", WorkerName, processed);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    // The app is shutting down: stop quietly, this isn't an error.
                    break;
                }
                catch (Exception ex)
                {
                    // Any other failure: log and count it, then carry on; the next run tries again.
                    activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
                    Metrics.RecordWorkerFailure(WorkerName);
                    logger.LogError(ex, "{Worker} iteration failed; retrying in {Interval}", WorkerName, interval);
                }
            }

            try
            {
                await Task.Delay(interval, Clock, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        logger.LogInformation("{Worker} stopped", WorkerName);
    }
}
