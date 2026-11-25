namespace PaymentInstructions.Domain.Inbox;

public sealed record InboxRejection
{
    public required Guid? SourceEventId { get; init; }

    public required string? AnnuityId { get; init; }

    public required InboxRejectionReason Reason { get; init; }

    public required string Detail { get; init; }

    public required DateTime OccurredAtUtc { get; init; }
}
