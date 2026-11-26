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

public static class ServiceCollectionExtensions
{
    public const string KafkaHealthCheckName = "kafka";

    /// <summary>The outbox producer, the annuity-activated consumer (a hosted service) and the broker health check.</summary>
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
