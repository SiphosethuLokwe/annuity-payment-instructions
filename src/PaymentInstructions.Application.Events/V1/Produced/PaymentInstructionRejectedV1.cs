namespace PaymentInstructions.Application.Events.V1.Produced;

/// <summary>Published when an activation could not become an instruction, so the activation side finds out.</summary>
/// <remarks>
/// Written to the outbox in the same save that moves the message to RejectedInboxMessage, then sent to Kafka by the
/// outbox job.
/// </remarks>
public sealed record PaymentInstructionRejectedV1
{
    /// <summary>This event's own id, so consumers can ignore it if it arrives twice.</summary>
    public required Guid EventId { get; init; }

    public string EventType { get; init; } = EventTypes.PaymentInstructionRejected;

    public int SchemaVersion { get; init; } = EventTypes.SchemaVersion;

    public required DateTime OccurredAt { get; init; }

    /// <summary>The eventId of the activation that was rejected; null if the payload was too broken to read one.</summary>
    public required Guid? SourceEventId { get; init; }

    /// <summary>The annuity, when it could be read and looked sane; otherwise null.</summary>
    public required string? AnnuityId { get; init; }

    /// <summary>Machine-readable reason, for example InvalidPayload, NotEligible, ActiveInstructionExists.</summary>
    public required string ReasonCode { get; init; }

    public required string Reason { get; init; }
}
