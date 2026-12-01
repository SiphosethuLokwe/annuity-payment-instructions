namespace PaymentInstructions.Application.Events.V1.Produced;

/// <summary>Published on every status change. No bank details, amounts or client personal data.</summary>
/// <remarks>
/// Built from the instruction's recorded transition and written to the outbox in the same transaction as the status
/// change, then sent to Kafka by the outbox job. Keyed by instruction, so one instruction's events stay in order.
/// </remarks>
public sealed record PaymentInstructionStatusChangedV1
{
    /// <summary>This event's own id, so consumers can ignore it if it arrives twice (delivery is at least once).</summary>
    public required Guid EventId { get; init; }

    public string EventType { get; init; } = EventTypes.PaymentInstructionStatusChanged;

    public int SchemaVersion { get; init; } = EventTypes.SchemaVersion;

    public required DateTime OccurredAt { get; init; }

    public required Guid InstructionId { get; init; }

    /// <summary>Our payment reference (P-...), the same value sent as the Idempotency-Key.</summary>
    public required string Reference { get; init; }

    public required string AnnuityId { get; init; }

    public required string Status { get; init; }

    /// <summary>Null for the first event, when the instruction was created.</summary>
    public required string? PreviousStatus { get; init; }

    /// <summary>Goes up by 1 on every change. A consumer ignores an event with a lower version than one it has seen.</summary>
    public required int StatusVersion { get; init; }
}
