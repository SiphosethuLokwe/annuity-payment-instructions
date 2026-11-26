using Confluent.Kafka;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Infrastructure.Kafka.Factories;

namespace PaymentInstructions.Infrastructure.Kafka.HealthChecks;

internal sealed class KafkaHealthCheck(KafkaClientConfigFactory configFactory, IOptions<KafkaOptions> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            using IAdminClient admin = new AdminClientBuilder(configFactory.Admin()).Build();
            Metadata metadata = await Task.Run(() => admin.GetMetadata(options.Value.HealthCheckTimeout), cancellationToken);
            return metadata.Brokers.Count > 0
                ? HealthCheckResult.Healthy($"{metadata.Brokers.Count} broker(s) reachable")
                : HealthCheckResult.Unhealthy("No Kafka brokers in metadata");
        }
        catch (KafkaException ex)
        {
            return HealthCheckResult.Unhealthy("Kafka unreachable", ex);
        }
    }
}
