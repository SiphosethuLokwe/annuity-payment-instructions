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
internal abstract class PollingWorker(
    IServiceScopeFactory scopeFactory,
    IPaymentInstructionMetrics metrics,
    TimeProvider timeProvider,
    ILogger logger) : BackgroundService
{
    protected IPaymentInstructionMetrics Metrics { get; } = metrics;

    protected TimeProvider Clock { get; } = timeProvider;

    protected abstract string WorkerName { get; }

    protected virtual TimeSpan Interval(IServiceProvider services) =>
        services.GetRequiredService<IOptions<ProcessingOptions>>().Value.PollInterval;

    protected abstract Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken);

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
                    break;
                }
                catch (Exception ex)
                {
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
