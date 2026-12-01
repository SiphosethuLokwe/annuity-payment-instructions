namespace MockPaymentService.Payments;

/// <summary>Body of <c>POST /payments</c>, as our service sends it.</summary>
/// <remarks>
/// A record, so two requests are equal only when every field matches. That is how a reused key with a different
/// body is detected.
/// </remarks>
public sealed record SubmitPaymentRequest
{
    public required string Reference { get; init; }
    public required string AnnuityId { get; init; }
    public required decimal Amount { get; init; }
    public required string Currency { get; init; }
    public required string Frequency { get; init; }
    public required int PaymentDay { get; init; }
    public required string BankAccountId { get; init; }
}
