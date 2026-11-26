namespace PaymentInstructions.Infrastructure.Persistence.Entities;

/// <summary>An event saved in the same transaction as the change it describes, published later by the outbox publisher.</summary>
internal sealed class OutboxMessage
{
    public long Id { get; init; }

    public required Guid EventId { get; init; }

    public required string Topic { get; init; }

    public required string MessageKey { get; init; }

    public required string EventType { get; init; }

    public required string Payload { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    public DateTime? PublishedAtUtc { get; set; }

    public int PublishAttempts { get; set; }

    public string? LastError { get; set; }
}
