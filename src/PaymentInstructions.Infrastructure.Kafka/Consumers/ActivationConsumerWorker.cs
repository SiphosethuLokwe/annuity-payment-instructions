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
/// <remarks>
/// Job 1. Registered as a hosted service by <c>AddKafka</c>. It only saves the raw message; turning it into a payment
/// instruction is <c>InstructionCreatorWorker</c>'s job, so Kafka is never held up by the eligibility check.
/// </remarks>
internal sealed class ActivationConsumerWorker(
    IServiceScopeFactory scopeFactory,
    KafkaClientConfigFactory configFactory,
    IOptions<KafkaTopicOptions> topics,
    IOptions<WorkerOptions> workerOptions,
    IPaymentInstructionMetrics metrics,
    TimeProvider timeProvider,
    ILogger<ActivationConsumerWorker> logger) : BackgroundService
{
    /// <summary>
    /// Starts the consume loop when the app starts, unless <c>Workers:ConsumerEnabled</c> is false (API tests).
    /// </summary>
    /// <remarks>
    /// The loop runs on its own long-running thread because <c>consumer.Consume</c> blocks; on the normal thread
    /// pool it would tie up a worker thread and could delay app startup.
    /// </remarks>
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!workerOptions.Value.ConsumerEnabled || !workerOptions.Value.IsSelected(WorkerNames.ActivationConsumer))
        {
            logger.LogInformation("Activation consumer is disabled by configuration");
            return Task.CompletedTask;
        }

        return Task.Factory.StartNew(() => ConsumeLoopAsync(stoppingToken), stoppingToken, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
    }

    /// <summary>
    /// Builds the consumer, subscribes to the activations topic and handles one message at a time until shutdown.
    /// </summary>
    /// <remarks>
    /// One at a time keeps the offset logic simple: a message's offset is stored only after it is in the inbox,
    /// so the stored offset is never ahead of what we've saved. <c>Close</c> in <c>finally</c> commits the stored
    /// offsets and leaves the group cleanly, so the partitions move to another copy straight away.
    /// </remarks>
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

    /// <summary>
    /// Waits for the next message. A non-fatal Kafka error is logged and counted, and the loop simply tries again
    /// (returns null). A fatal one is not caught, so the worker stops.
    /// </summary>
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

    /// <summary>
    /// Saves the message to the inbox through <c>AnnuityActivatedHandler</c>, then stores its offset. If the save
    /// fails (for example the database is down), seeks back to the same message and waits before trying again.
    /// </summary>
    /// <remarks>
    /// This order is the at-least-once guarantee: saved first, offset second. A crash between the two means Kafka
    /// hands the message over again, and the inbox's unique indexes recognise it as a duplicate. The other order
    /// could lose a message: offset stored, then the save fails, and Kafka never sends it again.
    /// A new scope per message gives each one its own DbContext.
    /// </remarks>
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
            // Go back to this message, so the next Consume returns it again instead of the one after it.
            consumer.Seek(result.TopicPartitionOffset);
            await Task.Delay(workerOptions.Value.ConsumerRetryDelay, timeProvider, stoppingToken);
        }
    }

    /// <summary>
    /// Marks the message as done for this consumer group. Auto-commit sends stored offsets to Kafka every few seconds.
    /// </summary>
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
