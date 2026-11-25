using PaymentInstructions.Application.Abstractions;
using PaymentInstructions.Application.Instructions;

namespace PaymentInstructions.Host.Workers;

internal sealed class SubmissionWorker(IServiceScopeFactory scopeFactory, IPaymentInstructionMetrics metrics, TimeProvider timeProvider, ILogger<SubmissionWorker> logger)
    : PollingWorker(scopeFactory, metrics, timeProvider, logger)
{
    protected override string WorkerName => WorkerNames.SubmissionWorker;

    protected override Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<SubmitDueInstructionsHandler>().SubmitDueAsync(cancellationToken);
}
