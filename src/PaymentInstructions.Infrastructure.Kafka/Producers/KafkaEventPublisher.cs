using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Infrastructure.Kafka.Constants;
using PaymentInstructions.Infrastructure.Kafka.Factories;

namespace PaymentInstructions.Infrastructure.Kafka.Producers;

/// <summary>One long-lived idempotent producer (Acks = All). Returns only when the broker has acknowledged.</summary>
/// <remarks>
/// Used by <c>PublishOutboxHandler</c> (job 5). Because it waits for the acknowledgement, the outbox row is marked
/// published only once Kafka really has the event. If this throws, the row stays unpublished and is sent next time.
/// </remarks>
internal sealed class KafkaEventPublisher : IEventPublisher, IDisposable
{
    private static readonly TimeSpan FlushTimeout = TimeSpan.FromSeconds(10);

    private readonly IProducer<string, string> _producer;
    private readonly ILogger<KafkaEventPublisher> _logger;

    /// <summary>Creates the producer once for the life of the app; producer errors are logged as warnings.</summary>
    public KafkaEventPublisher(KafkaClientConfigFactory configFactory, ILogger<KafkaEventPublisher> logger)
    {
        _logger = logger;
        _producer = new ProducerBuilder<string, string>(configFactory.Producer())
            .SetErrorHandler((_, error) => logger.LogWarning("Kafka producer error: {Reason} (fatal: {IsFatal})", error.Reason, error.IsFatal))
            .Build();
    }

    /// <summary>
    /// Sends one outbox event to its topic and waits for Kafka to confirm it. The key decides the partition: for a
    /// status change it is the instruction id, so all events for one instruction stay in order; for a rejection it
    /// is the annuity id. The event id, event type and trace
    /// context go in headers.
    /// </summary>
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

    /// <summary>
    /// On shutdown, waits up to 10 s for any messages still in the producer's buffer to be sent, then closes it.
    /// </summary>
    public void Dispose()
    {
        _producer.Flush(FlushTimeout);
        _producer.Dispose();
    }
}
