using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Infrastructure.Kafka.Constants;
using PaymentInstructions.Infrastructure.Kafka.Factories;

namespace PaymentInstructions.Infrastructure.Kafka.Producers;

/// <summary>One long-lived idempotent producer (Acks = All). Returns only when the broker has acknowledged.</summary>
internal sealed class KafkaEventPublisher : IEventPublisher, IDisposable
{
    private static readonly TimeSpan FlushTimeout = TimeSpan.FromSeconds(10);

    private readonly IProducer<string, string> _producer;
    private readonly ILogger<KafkaEventPublisher> _logger;

    public KafkaEventPublisher(KafkaClientConfigFactory configFactory, ILogger<KafkaEventPublisher> logger)
    {
        _logger = logger;
        _producer = new ProducerBuilder<string, string>(configFactory.Producer())
            .SetErrorHandler((_, error) => logger.LogWarning("Kafka producer error: {Reason} (fatal: {IsFatal})", error.Reason, error.IsFatal))
            .Build();
    }

    public async Task PublishAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        Message<string, string> message = new()
        {
            Key = envelope.MessageKey,
            Value = envelope.Payload,
            Headers = new Headers
            {
                { KafkaHeaders.EventId, Encoding.UTF8.GetBytes(envelope.EventId.ToString()) },
                { KafkaHeaders.EventType, Encoding.UTF8.GetBytes(envelope.EventType) },
            },
        };

        if (envelope.TraceParent is { Length: > 0 } traceParent)
        {
            message.Headers.Add(KafkaHeaders.TraceParent, Encoding.UTF8.GetBytes(traceParent));
        }

        try
        {
            DeliveryResult<string, string> result = await _producer.ProduceAsync(envelope.Topic, message, cancellationToken);
            _logger.LogDebug("Published {EventType} {EventId} to {TopicPartitionOffset}", envelope.EventType, envelope.EventId, result.TopicPartitionOffset);
        }
        catch (ProduceException<string, string> ex)
        {
            _logger.LogError(ex, "Could not publish {EventType} {EventId} to {Topic}: {Reason}", envelope.EventType, envelope.EventId, envelope.Topic, ex.Error.Reason);
            throw;
        }
    }

    public void Dispose()
    {
        _producer.Flush(FlushTimeout);
        _producer.Dispose();
    }
}
