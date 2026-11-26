namespace PaymentInstructions.Domain.Models.Queries;

public sealed record PaymentInstructionView
{
    public required Guid Id { get; init; }

    public required string Reference { get; init; }

    public required string AnnuityId { get; init; }

    public required string Status { get; init; }

    public required int StatusVersion { get; init; }

    public required decimal Amount { get; init; }

    public required string Currency { get; init; }

    public required string Frequency { get; init; }

    public required int PaymentDay { get; init; }

    public required int SubmissionAttempts { get; init; }

    public required int ReconciliationAttempts { get; init; }

    public required string? ExternalPaymentId { get; init; }

    public required string? LastErrorCode { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    public required DateTime UpdatedAtUtc { get; init; }
}
