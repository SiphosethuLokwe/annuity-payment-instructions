using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Events.Models;
using PaymentInstructions.Application.Handlers.Kafka.Consumers;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Infrastructure.Kafka.Factories;

namespace PaymentInstructions.Infrastructure.Kafka.Consumers;

/// <summary>
/// Reads annuities.activated.v1 and saves every message to the inbox. The offset is stored only after the
/// inbox insert committed (or was refused as a duplicate). If the database is down, the consumer seeks back
/// to the same message and tries again; it never skips ahead.
/// </summary>
internal sealed class ActivationConsumerWorker(
    IServiceScopeFactory scopeFactory,
    KafkaClientConfigFactory configFactory,
    IOptions<KafkaTopicOptions> topics,
    IOptions<WorkerOptions> workerOptions,
    IPaymentInstructionMetrics metrics,
    TimeProvider timeProvider,
    ILogger<ActivationConsumerWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!workerOptions.Value.ConsumerEnabled)
        {
            logger.LogInformation("Activation consumer is disabled by configuration");
            return Task.CompletedTask;
        }

        return Task.Factory.StartNew(() => ConsumeLoopAsync(stoppingToken), stoppingToken, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
    }

    private async Task ConsumeLoopAsync(CancellationToken stoppingToken)
    {
        string topic = topics.Value.Activations;
        using IConsumer<string, string> consumer = new ConsumerBuilder<string, string>(configFactory.Consumer())
            .SetErrorHandler((_, error) =>
            {
                metrics.RecordConsumerError();
                logger.LogWarning("Kafka consumer error: {Reason} (fatal: {IsFatal})", error.Reason, error.IsFatal);
            })
            .SetPartitionsAssignedHandler((_, partitions) => logger.LogInformation("Assigned {Partitions}", string.Join(", ", partitions)))
            .SetPartitionsRevokedHandler((_, partitions) => logger.LogInformation("Revoked {Partitions}", string.Join(", ", partitions)))
            .Build();

        consumer.Subscribe(topic);
        logger.LogInformation("Consuming {Topic} as group {GroupId}", topic, configFactory.Consumer().GroupId);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string>? result = Consume(consumer, stoppingToken);
                if (result?.Message is null)
                {
                    continue;
                }

                await SaveToInboxThenStoreOffsetAsync(consumer, result, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Activation consumer stopping");
        }
        finally
        {
            consumer.Close();
        }
    }

    private ConsumeResult<string, string>? Consume(IConsumer<string, string> consumer, CancellationToken stoppingToken)
    {
        try
        {
            return consumer.Consume(stoppingToken);
        }
        catch (ConsumeException ex) when (!ex.Error.IsFatal)
        {
            metrics.RecordConsumerError();
            logger.LogWarning(ex, "Transient consume error: {Reason}", ex.Error.Reason);
            return null;
        }
    }

    private async Task SaveToInboxThenStoreOffsetAsync(IConsumer<string, string> consumer, ConsumeResult<string, string> result, CancellationToken stoppingToken)
    {
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            AnnuityActivatedHandler handler = scope.ServiceProvider.GetRequiredService<AnnuityActivatedHandler>();
            await handler.SaveToInboxAsync(
                new ConsumedMessage
                {
                    Topic = result.Topic,
                    Partition = result.Partition.Value,
                    Offset = result.Offset.Value,
                    Payload = result.Message.Value ?? string.Empty,
                    TraceParent = TraceParentHeader.Read(result.Message.Headers),
                },
                stoppingToken);

            StoreOffset(consumer, result);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Not stored: the message is redelivered after restart, and the inbox absorbs any duplicate.
            throw;
        }
        catch (Exception ex)
        {
            metrics.RecordWorkerFailure(WorkerNames.ActivationConsumer);
            logger.LogError(ex, "Could not save {TopicPartitionOffset} to the inbox; retrying the same message in {Delay}", result.TopicPartitionOffset, workerOptions.Value.ConsumerRetryDelay);
            consumer.Seek(result.TopicPartitionOffset);
            await Task.Delay(workerOptions.Value.ConsumerRetryDelay, timeProvider, stoppingToken);
        }
    }

    private void StoreOffset(IConsumer<string, string> consumer, ConsumeResult<string, string> result)
    {
        try
        {
            consumer.StoreOffset(result);
        }
        catch (KafkaException ex)
        {
            // The partition was revoked mid-message; the new owner redelivers it and the inbox de-duplicates.
            logger.LogWarning(ex, "Could not store offset {TopicPartitionOffset}", result.TopicPartitionOffset);
        }
    }
}
