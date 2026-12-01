namespace PaymentInstructions.Domain.Models;

/// <summary>
/// A read-only copy of one unpublished outbox row: just what is needed to send it to Kafka.
/// </summary>
/// <remarks>
/// Read by <c>OutboxStore.ReadUnpublishedAsync</c> and sent by <c>KafkaEventPublisher</c>. A separate record, not the
/// <c>OutboxMessage</c> entity, so the publisher can't accidentally change the row and EF Core doesn't track it.
/// </remarks>
public sealed record OutboxEnvelope
{
    /// <summary>The outbox row id, used to mark that row as published afterwards.</summary>
    public required long Id { get; init; }

    public required Guid EventId { get; init; }

    public required string Topic { get; init; }

    public required string MessageKey { get; init; }

    public required string EventType { get; init; }

    public required string Payload { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    public required string? TraceParent { get; init; }
}
