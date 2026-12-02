namespace MockPaymentService.Payments;

/// <summary>The stored outcome of one payment that was carried out. Replays and status lookups return this.</summary>
internal sealed record PaymentResult
{
    public required string Reference { get; init; }
    public required PaymentStatus Status { get; init; }
    public string? PaymentId { get; init; }
    public string? ReasonCode { get; init; }
}
