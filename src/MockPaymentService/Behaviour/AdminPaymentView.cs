using MockPaymentService.Payments;

namespace MockPaymentService.Behaviour;

public sealed record AdminPaymentView
{
    public required string IdempotencyKey { get; init; }
    public required string Reference { get; init; }
    public string? PaymentId { get; init; }
    public PaymentStatus? Status { get; init; }
    public string? ReasonCode { get; init; }
    public required int RequestsReceived { get; init; }
    public required int Executions { get; init; }

    internal static AdminPaymentView From(PaymentEntry entry) => new()
    {
        IdempotencyKey = entry.IdempotencyKey,
        Reference = entry.Request.Reference,
        PaymentId = entry.Result?.PaymentId,
        Status = entry.Result?.Status,
        ReasonCode = entry.Result?.ReasonCode,
        RequestsReceived = entry.RequestsReceived,
        Executions = entry.Executions,
    };
}
