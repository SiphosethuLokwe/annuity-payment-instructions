using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

public sealed record KafkaOptions
{
    public const string SectionName = "Kafka";

    [Required]
    public required string BootstrapServers { get; init; }

    /// <summary>Plaintext or SaslPlaintext locally; SaslSsl in production.</summary>
    public string SecurityProtocol { get; init; } = "Plaintext";

    public string SaslMechanism { get; init; } = "Plain";

    public string? SaslUsername { get; init; }

    public string? SaslPassword { get; init; }

    public string ConsumerGroupId { get; init; } = "payment-instruction-service";

    public string ClientId { get; init; } = "payment-instruction-service";

    public TimeSpan HealthCheckTimeout { get; init; } = TimeSpan.FromSeconds(3);
}
