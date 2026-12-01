namespace PaymentInstructions.Application.Service.Models;

/// <summary>An operator's decision about one instruction in ManualReview, built by the review endpoint.</summary>
public sealed record ResolveManualReviewCommand
{
    public required Guid InstructionId { get; init; }

    public required ReviewDecision Decision { get; init; }

    /// <summary>Why, in the operator's words. Goes on the audit row, so no client personal data.</summary>
    public required string Reason { get; init; }

    /// <summary>Required for <see cref="ReviewDecision.MarkSucceeded"/>: the provider's payment id.</summary>
    public required string? ExternalPaymentId { get; init; }

    /// <summary>Who decided, taken from the caller's token. Becomes the audit actor.</summary>
    public required string Actor { get; init; }
}
