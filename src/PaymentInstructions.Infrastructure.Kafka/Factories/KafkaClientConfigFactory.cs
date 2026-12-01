using Confluent.Kafka;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;

namespace PaymentInstructions.Infrastructure.Kafka.Factories;

/// <summary>
/// Builds the Confluent.Kafka settings for the producer, the consumer and the admin client from
/// <see cref="KafkaOptions"/>, so the connection and security settings are written in one place.
/// </summary>
public sealed class KafkaClientConfigFactory(IOptions<KafkaOptions> options)
{
    private readonly KafkaOptions _options = options.Value;

    /// <summary>
    /// Producer settings for <c>KafkaEventPublisher</c>. <c>Acks.All</c>: a send counts only when every in-sync
    /// replica has the message, so a broker failing right after can't lose it. <c>EnableIdempotence</c>: the
    /// producer's own retries can't write the same message twice or out of order.
    /// </summary>
    public ProducerConfig Producer() => Apply(new ProducerConfig
    {
        Acks = Acks.All,
        EnableIdempotence = true,
        MessageSendMaxRetries = 5,
    });

    /// <summary>
    /// Offsets are stored only after the message is safely in the inbox (EnableAutoOffsetStore = false);
    /// auto-commit then commits what was stored. A brand-new group starts at the earliest message:
    /// skipping an activation would mean never paying the client.
    /// </summary>
    public ConsumerConfig Consumer() => Apply(new ConsumerConfig
    {
        GroupId = _options.ConsumerGroupId,
        AutoOffsetReset = AutoOffsetReset.Earliest,
        EnableAutoCommit = true,
        EnableAutoOffsetStore = false,
        EnablePartitionEof = false,
    });

    /// <summary>Admin client settings, used only by <c>KafkaHealthCheck</c> to ask the brokers for metadata.</summary>
    public AdminClientConfig Admin() => Apply(new AdminClientConfig());

    /// <summary>
    /// Adds the settings every client needs: brokers, client id and security. The SASL user and password are set only
    /// when the protocol uses SASL (docker-compose uses SaslPlaintext; appsettings defaults to Plaintext).
    /// </summary>
    private T Apply<T>(T config)
        where T : ClientConfig
    {
        config.BootstrapServers = _options.BootstrapServers;
        config.ClientId = _options.ClientId;
        config.SecurityProtocol = Enum.Parse<SecurityProtocol>(_options.SecurityProtocol, ignoreCase: true);
        if (config.SecurityProtocol is Confluent.Kafka.SecurityProtocol.SaslPlaintext or Confluent.Kafka.SecurityProtocol.SaslSsl)
        {
            config.SaslMechanism = Enum.Parse<SaslMechanism>(_options.SaslMechanism, ignoreCase: true);
            config.SaslUsername = _options.SaslUsername;
            config.SaslPassword = _options.SaslPassword;
        }

        return config;
    }
}
