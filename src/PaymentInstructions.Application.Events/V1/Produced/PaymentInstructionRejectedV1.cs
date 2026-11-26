namespace PaymentInstructions.Application.Events.V1.Produced;

/// <summary>Published when an activation could not become an instruction, so the activation side finds out.</summary>
public sealed record PaymentInstructionRejectedV1
{
    public required Guid EventId { get; init; }

    public string EventType { get; init; } = EventTypes.PaymentInstructionRejected;

    public int SchemaVersion { get; init; } = EventTypes.SchemaVersion;

    public required DateTime OccurredAt { get; init; }

    public required Guid? SourceEventId { get; init; }

    public required string? AnnuityId { get; init; }

    public required string ReasonCode { get; init; }

    public required string Reason { get; init; }
}
