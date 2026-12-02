namespace PaymentInstructions.Domain.Entities;

/// <summary>An event saved in the same transaction as the change it describes, published later by the outbox publisher.</summary>
/// <remarks>
/// Written by <c>PaymentInstructionsDbContext.SaveChangesAsync</c> (through <c>OutboxMessageFactory</c>) for every
/// status change and every inbox rejection. Sent to Kafka by <c>PublishOutboxHandler</c>. Without the outbox, a crash
/// between saving a change and publishing its event would lose the event, or publish an event for a change that
/// was never saved.
/// </remarks>
public sealed class OutboxMessage
{
    /// <summary>Database identity. Increases with every row, so it gives the order events must be sent in.</summary>
    public long Id { get; init; }

    /// <summary>Unique id of the event. Consumers use it to ignore an event they have already handled.</summary>
    public required Guid EventId { get; init; }

    /// <summary>The Kafka topic to send it to.</summary>
    public required string Topic { get; init; }

    /// <summary>
    /// The Kafka message key: the instruction id for status events, the annuity id for rejections. Kafka keeps
    /// messages with the same key in one partition, so one instruction's events stay in order.
    /// </summary>
    public required string MessageKey { get; init; }

    /// <summary>What kind of event it is, also sent as a Kafka header.</summary>
    public required string EventType { get; init; }

    /// <summary>The event body as JSON. A check constraint makes sure it is valid JSON.</summary>
    public required string Payload { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    /// <summary>W3C trace context of the change, sent as the traceparent header so consumers continue the trace.</summary>
    public required string? TraceParent { get; init; }

    /// <summary>Null until Kafka has confirmed it. The publisher only reads rows where this is null.</summary>
    public DateTime? PublishedAtUtc { get; set; }

    /// <summary>How many times sending it has failed. For diagnosis; there is no limit.</summary>
    public int PublishAttempts { get; set; }

    /// <summary>The error from the last failed send, cut to 500 characters. Cleared when it is published.</summary>
    public string? LastError { get; set; }
}
