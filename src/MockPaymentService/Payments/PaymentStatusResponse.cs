namespace MockPaymentService.Payments;

/// <summary>Body of <c>GET /payments/{reference}</c>.</summary>
public sealed record PaymentStatusResponse
{
    public string? PaymentId { get; init; }
    public required string Reference { get; init; }
    public required PaymentLookupStatus Status { get; init; }
    public string? ReasonCode { get; init; }

    /// <summary>Builds the response from the stored result, turning Rejected into Failed.</summary>
    internal static PaymentStatusResponse From(PaymentResult result) => new()
    {
        PaymentId = result.PaymentId,
        Reference = result.Reference,
        Status = result.Status switch
        {
            PaymentStatus.Succeeded => PaymentLookupStatus.Succeeded,
            PaymentStatus.Rejected => PaymentLookupStatus.Failed,
            PaymentStatus.Cancelled => PaymentLookupStatus.Cancelled,
            _ => throw new InvalidOperationException($"Unhandled payment status {result.Status}."),
        },
        ReasonCode = result.ReasonCode,
    };
}
