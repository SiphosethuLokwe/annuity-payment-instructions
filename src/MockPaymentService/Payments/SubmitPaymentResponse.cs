namespace MockPaymentService.Payments;

public sealed record SubmitPaymentResponse
{
    public string? PaymentId { get; init; }
    public required string Reference { get; init; }
    public required PaymentStatus Status { get; init; }
    public string? ReasonCode { get; init; }

    internal static SubmitPaymentResponse From(PaymentResult result) => new()
    {
        PaymentId = result.PaymentId,
        Reference = result.Reference,
        Status = result.Status,
        ReasonCode = result.ReasonCode,
    };

    internal static SubmitPaymentResponse KeyReused(string reference) => new()
    {
        Reference = reference,
        Status = PaymentStatus.Rejected,
        ReasonCode = ReasonCodes.IdempotencyKeyReused,
    };
}
