using PaymentInstructions.Application.Abstractions;
using PaymentInstructions.Application.Instructions;

namespace PaymentInstructions.Host.Workers;

internal sealed class InstructionCreatorWorker(IServiceScopeFactory scopeFactory, IPaymentInstructionMetrics metrics, TimeProvider timeProvider, ILogger<InstructionCreatorWorker> logger)
    : PollingWorker(scopeFactory, metrics, timeProvider, logger)
{
    protected override string WorkerName => WorkerNames.InstructionCreator;

    protected override Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<CreateInstructionFromInboxHandler>().ProcessDueAsync(cancellationToken);
}
