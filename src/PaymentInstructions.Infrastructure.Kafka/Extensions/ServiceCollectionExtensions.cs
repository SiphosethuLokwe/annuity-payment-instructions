using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Application.Constants;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Infrastructure.Kafka.Consumers;
using PaymentInstructions.Infrastructure.Kafka.Factories;
using PaymentInstructions.Infrastructure.Kafka.HealthChecks;
using PaymentInstructions.Infrastructure.Kafka.Producers;

namespace PaymentInstructions.Infrastructure.Kafka.Extensions;

/// <summary>Registers everything Kafka with dependency injection.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>The name the Kafka check has in the <c>/health/ready</c> response.</summary>
    public const string KafkaHealthCheckName = "kafka";

    /// <summary>The outbox producer, the annuity-activated consumer (a hosted service) and the broker health check.</summary>
    /// <remarks>
    /// Called by <c>DependencyRegistration</c> (Presentation.Api). The producer and config factory are singletons:
    /// a Kafka producer is expensive to create and is meant to be shared for the life of the app. The health check is
    /// tagged "ready", so the instance is taken out of the load balancer while Kafka is unreachable.
    /// </remarks>
    public static IServiceCollection AddKafka(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<KafkaOptions>().Bind(configuration.GetSection(KafkaOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();

        services.AddSingleton<KafkaClientConfigFactory>();
        services.AddSingleton<IEventPublisher, KafkaEventPublisher>();
        services.AddHostedService<ActivationConsumerWorker>();

        services.AddHealthChecks().AddCheck<KafkaHealthCheck>(KafkaHealthCheckName, tags: [HealthCheckTags.Ready]);

        return services;
    }
}
