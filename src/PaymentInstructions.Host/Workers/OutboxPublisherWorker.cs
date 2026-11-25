using PaymentInstructions.Application.Abstractions;
using PaymentInstructions.Application.Outbox;

namespace PaymentInstructions.Host.Workers;

internal sealed class OutboxPublisherWorker(IServiceScopeFactory scopeFactory, IPaymentInstructionMetrics metrics, TimeProvider timeProvider, ILogger<OutboxPublisherWorker> logger)
    : PollingWorker(scopeFactory, metrics, timeProvider, logger)
{
    protected override string WorkerName => WorkerNames.OutboxPublisher;

    protected override Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<PublishOutboxHandler>().PublishPendingAsync(cancellationToken);
}
