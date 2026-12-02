using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.Application.BackgroundJobs;

/// <summary>
/// Job 5: every poll interval (<c>Processing:PollInterval</c>, default 1 s), publishes saved status and rejection events from the outbox table to Kafka, in order.
/// </summary>
/// <remarks>
/// Only a thin timer: the loop, error handling and DI scope come from <see cref="PollingWorker"/>, and the actual
/// work is in <see cref="PublishOutboxHandler"/>.
/// </remarks>
internal sealed class OutboxPublisherWorker(IServiceScopeFactory scopeFactory, IPaymentInstructionMetrics metrics, TimeProvider timeProvider, ILogger<OutboxPublisherWorker> logger)
    : PollingWorker(scopeFactory, metrics, timeProvider, logger)
{
    protected override string WorkerName => WorkerNames.OutboxPublisher;

    /// <summary>One run of the job: resolves the handler from this run's DI scope and returns how many items it handled.</summary>
    protected override Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<PublishOutboxHandler>().PublishUnsentEventsAsync(cancellationToken);
}
