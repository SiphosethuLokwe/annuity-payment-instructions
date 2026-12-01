using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.Application.BackgroundJobs.Extensions;

/// <summary>Registers the background jobs. Called once at startup by the host's dependency registration.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// The background workers (hosted services). All are registered; each checks its Workers:* switch when it
    /// starts (configuration is read late, so tests can override it). The Kafka consumer is registered by AddKafka.
    /// </summary>
    public static IServiceCollection AddBackgroundJobs(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<WorkerOptions>()
            .Bind(configuration.GetSection(WorkerOptions.SectionName))
            .Validate(
                o => o.Only.All(name => WorkerNames.All.Contains(name, StringComparer.OrdinalIgnoreCase)),
                $"Workers:Only may only name these workers: {string.Join(", ", WorkerNames.All)}.")
            .ValidateOnStart();

        services.AddHostedService<InstructionCreatorWorker>();
        services.AddHostedService<InstructionSubmitterWorker>();
        services.AddHostedService<InstructionReconcilerWorker>();
        services.AddHostedService<OutboxPublisherWorker>();
        services.AddHostedService<StatusGaugeWorker>();
        services.AddHostedService<ArchiveWorker>();

        return services;
    }
}
