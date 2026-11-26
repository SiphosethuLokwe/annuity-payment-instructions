using Confluent.Kafka;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;

namespace PaymentInstructions.Infrastructure.Kafka.Factories;

public sealed class KafkaClientConfigFactory(IOptions<KafkaOptions> options)
{
    private readonly KafkaOptions _options = options.Value;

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

    public AdminClientConfig Admin() => Apply(new AdminClientConfig());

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
