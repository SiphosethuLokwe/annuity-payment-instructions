using PaymentInstructions.Application.Abstractions;
using PaymentInstructions.Application.Instructions;

namespace PaymentInstructions.Host.Workers;

internal sealed class ReconciliationWorker(IServiceScopeFactory scopeFactory, IPaymentInstructionMetrics metrics, TimeProvider timeProvider, ILogger<ReconciliationWorker> logger)
    : PollingWorker(scopeFactory, metrics, timeProvider, logger)
{
    protected override string WorkerName => WorkerNames.ReconciliationWorker;

    protected override Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<ReconcileInstructionsHandler>().ReconcileDueAsync(cancellationToken);
}
