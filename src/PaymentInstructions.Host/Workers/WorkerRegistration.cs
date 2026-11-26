namespace PaymentInstructions.Host.Workers;

internal static class WorkerRegistration
{
    /// <summary>All workers are registered; each checks its Workers:* switch when it starts (configuration is read late, so tests can override it).</summary>
    public static IServiceCollection AddWorkers(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<WorkerOptions>().Bind(configuration.GetSection(WorkerOptions.SectionName));

        services.AddHostedService<ActivationConsumerWorker>();
        services.AddHostedService<InstructionCreatorWorker>();
        services.AddHostedService<SubmissionWorker>();
        services.AddHostedService<ReconciliationWorker>();
        services.AddHostedService<OutboxPublisherWorker>();
        services.AddHostedService<StatusGaugeWorker>();
        services.AddHostedService<ArchiveWorker>();

        return services;
    }
}
