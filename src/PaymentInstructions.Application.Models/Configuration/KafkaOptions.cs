using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>
/// How to connect to Kafka (<c>Kafka</c> section): brokers, security and this service's consumer group.
/// </summary>
/// <remarks>
/// Read by <c>KafkaClientConfigFactory</c>, which builds the consumer, producer and admin client settings from it.
/// The SASL password comes from Vault, not from appsettings.
/// </remarks>
public sealed record KafkaOptions
{
    public const string SectionName = "Kafka";

    [Required]
    public required string BootstrapServers { get; init; }

    /// <summary>Plaintext or SaslPlaintext locally; SaslSsl in production.</summary>
    public string SecurityProtocol { get; init; } = "Plaintext";

    public string SaslMechanism { get; init; } = "Plain";

    /// <summary>This service's own Kafka user. Kafka ACLs decide which topics it may read and write.</summary>
    public string? SaslUsername { get; init; }

    public string? SaslPassword { get; init; }

    /// <summary>
    /// All copies of the service share this group, so Kafka gives each partition to one copy only and the group's
    /// committed offsets say how far it has read.
    /// </summary>
    public string ConsumerGroupId { get; init; } = "payment-instruction-service";

    /// <summary>The name this service shows to the brokers, useful in broker logs.</summary>
    public string ClientId { get; init; } = "payment-instruction-service";

    /// <summary>How long the health check waits for the brokers before reporting Kafka as unhealthy.</summary>
    public TimeSpan HealthCheckTimeout { get; init; } = TimeSpan.FromSeconds(3);
}
