namespace PaymentInstructions.Domain.Models;

public sealed record SubmissionOutcome
{
    public required SubmissionOutcomeKind Kind { get; init; }

    public string? ExternalPaymentId { get; init; }

    public required string Code { get; init; }
}
