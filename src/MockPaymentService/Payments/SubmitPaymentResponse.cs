namespace MockPaymentService.Payments;

/// <summary>Body of the <c>POST /payments</c> answer (200 or 422).</summary>
public sealed record SubmitPaymentResponse
{
    public string? PaymentId { get; init; }
    public required string Reference { get; init; }
    public required PaymentStatus Status { get; init; }
    public string? ReasonCode { get; init; }

    /// <summary>Builds the response from a stored result.</summary>
    internal static SubmitPaymentResponse From(PaymentResult result) => new()
    {
        PaymentId = result.PaymentId,
        Reference = result.Reference,
        Status = result.Status,
        ReasonCode = result.ReasonCode,
    };

    /// <summary>The 422 answer for a key used before with a different body.</summary>
    internal static SubmitPaymentResponse KeyReused(string reference) => new()
    {
        Reference = reference,
        Status = PaymentStatus.Rejected,
        ReasonCode = ReasonCodes.IdempotencyKeyReused,
    };
}
