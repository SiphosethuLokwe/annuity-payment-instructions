namespace PaymentInstructions.Domain.Models;

public sealed record OutboxEnvelope
{
    public required long Id { get; init; }

    public required Guid EventId { get; init; }

    public required string Topic { get; init; }

    public required string MessageKey { get; init; }

    public required string EventType { get; init; }

    public required string Payload { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    public required string? TraceParent { get; init; }
}
