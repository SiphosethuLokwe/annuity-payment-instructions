namespace PaymentInstructions.Domain.Models;

/// <summary>The body we POST to the Payment Service for one instruction.</summary>
/// <remarks>
/// Built from the instruction by <c>SubmitDueInstructionsHandler</c> (<c>ToSubmission</c>) and sent by
/// <c>PaymentServiceClient</c>. Only what the Payment Service needs: no internal ids or attempt counts.
/// </remarks>
public sealed record PaymentSubmission
{
    /// <summary>Our reference (P-10001). Also sent as the Idempotency-Key header.</summary>
    public required string Reference { get; init; }

    public required string AnnuityId { get; init; }

    public required decimal Amount { get; init; }

    public required string Currency { get; init; }

    /// <summary>The frequency as text, for example "MONTHLY".</summary>
    public required string Frequency { get; init; }

    public required int PaymentDay { get; init; }

    public required string BankAccountId { get; init; }
}
