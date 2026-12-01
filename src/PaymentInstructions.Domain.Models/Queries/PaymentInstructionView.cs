namespace PaymentInstructions.Domain.Models.Queries;

/// <summary>What the status API returns for one payment instruction.</summary>
/// <remarks>
/// Built by <c>PaymentInstructionReadStore</c> for <c>StatusEndpoints</c> and returned by <c>ManualReviewEndpoints</c>
/// after a decision. A separate read model, so the API never exposes the entity and can't change it by accident.
/// Status and frequency are text, so callers don't need to know our numbers.
/// </remarks>
public sealed record PaymentInstructionView
{
    public required Guid Id { get; init; }

    public required string Reference { get; init; }

    public required string AnnuityId { get; init; }

    public required string Status { get; init; }

    /// <summary>How many status changes it has had. Matches the latest entry in the history.</summary>
    public required int StatusVersion { get; init; }

    public required decimal Amount { get; init; }

    public required string Currency { get; init; }

    public required string Frequency { get; init; }

    public required int PaymentDay { get; init; }

    public required int SubmissionAttempts { get; init; }

    public required int ReconciliationAttempts { get; init; }

    /// <summary>The Payment Service's own id for the payment, once it has succeeded.</summary>
    public required string? ExternalPaymentId { get; init; }

    /// <summary>Why the last attempt or check didn't succeed (for example <c>HTTP_503</c>). Useful when it is stuck.</summary>
    public required string? LastErrorCode { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    public required DateTime UpdatedAtUtc { get; init; }
}
