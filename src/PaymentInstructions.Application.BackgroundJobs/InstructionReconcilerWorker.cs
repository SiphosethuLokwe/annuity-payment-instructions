using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.Application.BackgroundJobs;

internal sealed class InstructionReconcilerWorker(IServiceScopeFactory scopeFactory, IPaymentInstructionMetrics metrics, TimeProvider timeProvider, ILogger<InstructionReconcilerWorker> logger)
    : PollingWorker(scopeFactory, metrics, timeProvider, logger)
{
    protected override string WorkerName => WorkerNames.InstructionReconciler;

    protected override Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<ReconcileInstructionsHandler>().ReconcileUnknownInstructionsAsync(cancellationToken);
}
