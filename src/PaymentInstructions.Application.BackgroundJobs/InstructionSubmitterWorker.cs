using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.Application.BackgroundJobs;

internal sealed class InstructionSubmitterWorker(IServiceScopeFactory scopeFactory, IPaymentInstructionMetrics metrics, TimeProvider timeProvider, ILogger<InstructionSubmitterWorker> logger)
    : PollingWorker(scopeFactory, metrics, timeProvider, logger)
{
    protected override string WorkerName => WorkerNames.InstructionSubmitter;

    protected override Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<SubmitDueInstructionsHandler>().SubmitPendingInstructionsAsync(cancellationToken);
}
