namespace PaymentInstructions.Domain.Models;

/// <summary>The answer to "please cancel this payment" from <c>IPaymentServiceClient.CancelAsync</c>.</summary>
/// <remarks>
/// <c>ReconcileInstructionsHandler</c> picks the next step from <see cref="Kind"/>: Cancelled, back to Succeeded
/// (Refused), ManualReview (NotFound) or try again later (Inconclusive).
/// </remarks>
public sealed record CancelOutcome
{
    public required CancelOutcomeKind Kind { get; init; }

    /// <summary>A short code saying what was seen (for example the refusal reason or <c>HTTP_503</c>). Saved as the last error.</summary>
    public required string Code { get; init; }
}
