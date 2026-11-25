namespace MockPaymentService.Payments;

internal sealed record PaymentResult
{
    public required string Reference { get; init; }
    public required PaymentStatus Status { get; init; }
    public string? PaymentId { get; init; }
    public string? ReasonCode { get; init; }
}
