using Confluent.Kafka;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Infrastructure.Kafka.Factories;

namespace PaymentInstructions.Infrastructure.Kafka.HealthChecks;

/// <summary>
/// The "is Kafka reachable?" part of <c>/health/ready</c>: asks the brokers for metadata and is healthy if at least
/// one broker answers within <c>Kafka:HealthCheckTimeout</c>.
/// </summary>
internal sealed class KafkaHealthCheck(KafkaClientConfigFactory configFactory, IOptions<KafkaOptions> options) : IHealthCheck
{
    /// <summary>
    /// Builds a short-lived admin client and asks for cluster metadata. <c>GetMetadata</c> blocks, so it runs on
    /// <c>Task.Run</c> to keep the request thread free.
    /// </summary>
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
