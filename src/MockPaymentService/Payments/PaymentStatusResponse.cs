namespace MockPaymentService.Payments;

public sealed record PaymentStatusResponse
{
    public string? PaymentId { get; init; }
    public required string Reference { get; init; }
    public required PaymentLookupStatus Status { get; init; }
    public string? ReasonCode { get; init; }

    internal static PaymentStatusResponse From(PaymentResult result) => new()
    {
        PaymentId = result.PaymentId,
        Reference = result.Reference,
        Status = result.Status == PaymentStatus.Succeeded ? PaymentLookupStatus.Succeeded : PaymentLookupStatus.Failed,
        ReasonCode = result.ReasonCode,
    };
}
