using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities;

public sealed record InboxRejection
{
    public required Guid? SourceEventId { get; init; }

    public required string? AnnuityId { get; init; }

    public required InboxRejectionReason Reason { get; init; }

    public required string Detail { get; init; }

    public required DateTime OccurredAtUtc { get; init; }
}
