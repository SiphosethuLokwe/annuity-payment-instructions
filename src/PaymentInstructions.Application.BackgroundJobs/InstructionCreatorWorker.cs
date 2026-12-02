using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.Application.BackgroundJobs;

/// <summary>
/// Job 2: every poll interval (<c>Processing:PollInterval</c>, default 1 s), turns Received inbox messages into Pending payment instructions (or rejects them).
/// </summary>
/// <remarks>
/// Only a thin timer: the loop, error handling and DI scope come from <see cref="PollingWorker"/>, and the actual
/// work is in <see cref="CreateInstructionFromInboxHandler"/>.
/// </remarks>
internal sealed class InstructionCreatorWorker(IServiceScopeFactory scopeFactory, IPaymentInstructionMetrics metrics, TimeProvider timeProvider, ILogger<InstructionCreatorWorker> logger)
    : PollingWorker(scopeFactory, metrics, timeProvider, logger)
{
    protected override string WorkerName => WorkerNames.InstructionCreator;

    /// <summary>One run of the job: resolves the handler from this run's DI scope and returns how many items it handled.</summary>
    protected override Task<int> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<CreateInstructionFromInboxHandler>().CreateInstructionsFromInboxAsync(cancellationToken);
}
