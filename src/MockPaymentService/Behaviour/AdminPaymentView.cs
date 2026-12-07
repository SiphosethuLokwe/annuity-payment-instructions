using MockPaymentService.Payments;

namespace MockPaymentService.Behaviour;

/// <summary>One row of <c>GET /admin/payments</c>: what the mock knows about one idempotency key.</summary>
public sealed record AdminPaymentView
{
    public required string IdempotencyKey { get; init; }
    public required string Reference { get; init; }
    public string? PaymentId { get; init; }
    public PaymentStatus? Status { get; init; }
    public string? ReasonCode { get; init; }
    /// <summary>How many POSTs arrived with this key, retries included.</summary>
    public required int RequestsReceived { get; init; }
    /// <summary>
    /// How many times the payment was actually carried out. Never more than 1: that is the idempotency guarantee
    /// the tests check.
    /// </summary>
    public required int Executions { get; init; }
    /// <summary>How many cancel requests reached this payment, retries and refused ones included.</summary>
    public required int CancelRequests { get; init; }

    /// <summary>Builds the row from the ledger entry.</summary>
    internal static AdminPaymentView From(PaymentEntry entry) => new()
    {
        IdempotencyKey = entry.IdempotencyKey,
        Reference = entry.Request.Reference,
        PaymentId = entry.Result?.PaymentId,
        Status = entry.Result?.Status,
        ReasonCode = entry.Result?.ReasonCode,
        RequestsReceived = entry.RequestsReceived,
        Executions = entry.Executions,
        CancelRequests = entry.CancelRequests,
    };
}
