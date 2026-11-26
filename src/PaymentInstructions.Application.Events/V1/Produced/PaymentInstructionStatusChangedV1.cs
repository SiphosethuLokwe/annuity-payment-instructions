namespace PaymentInstructions.Application.Events.V1.Produced;

/// <summary>Published on every status change. No bank details, amounts or client personal data.</summary>
public sealed record PaymentInstructionStatusChangedV1
{
    public required Guid EventId { get; init; }

    public string EventType { get; init; } = EventTypes.PaymentInstructionStatusChanged;

    public int SchemaVersion { get; init; } = EventTypes.SchemaVersion;

    public required DateTime OccurredAt { get; init; }

    public required Guid InstructionId { get; init; }

    public required string Reference { get; init; }

    public required string AnnuityId { get; init; }

    public required string Status { get; init; }

    public required string? PreviousStatus { get; init; }

    public required int StatusVersion { get; init; }
}
