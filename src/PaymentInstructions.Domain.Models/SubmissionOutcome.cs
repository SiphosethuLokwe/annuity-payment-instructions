namespace PaymentInstructions.Domain.Models;

/// <summary>What happened when we POSTed a payment, from <c>IPaymentServiceClient.SubmitAsync</c>.</summary>
/// <remarks>
/// <c>SubmitDueInstructionsHandler</c> picks the next status from <see cref="Kind"/>: Succeeded, Failed, back to
/// Pending (transient) or Unknown.
/// </remarks>
public sealed record SubmissionOutcome
{
    public required SubmissionOutcomeKind Kind { get; init; }

    /// <summary>The Payment Service's payment id. Only set when accepted; if it is missing the outcome is treated as Unknown.</summary>
    public string? ExternalPaymentId { get; init; }

    /// <summary>A short code saying what was seen (for example <c>TIMEOUT</c>, <c>HTTP_503</c> or the rejection reason). Saved as the last error.</summary>
    public required string Code { get; init; }
}
