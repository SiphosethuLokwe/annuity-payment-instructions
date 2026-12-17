namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Response.V1;

/// <summary>
/// The JSON reply of <c>POST /payments</c>, <c>GET /payments/{reference}</c> and the cancel. Everything is nullable
/// because we don't trust the other side to send it all; <c>PaymentClient</c> checks what's missing.
/// </summary>
internal sealed record PaymentResponse
{
    public string? PaymentId { get; init; }

    public string? Reference { get; init; }

    public string? Status { get; init; }

    public string? ReasonCode { get; init; }
}
