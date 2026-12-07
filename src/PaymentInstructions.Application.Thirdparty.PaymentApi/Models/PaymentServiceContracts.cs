namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Models;

/// <summary>
/// The JSON body of <c>POST /payments</c>. The reference also goes in the <c>Idempotency-Key</c> header.
/// </summary>
/// <remarks>
/// Built by <c>PaymentServiceClient.SubmitAsync</c>. Must be identical on every retry of the same instruction:
/// a different body with the same key gets <c>IDEMPOTENCY_KEY_REUSED</c>.
/// </remarks>
internal sealed record SubmitPaymentRequest
{
    public required string Reference { get; init; }

    public required string AnnuityId { get; init; }

    public required decimal Amount { get; init; }

    public required string Currency { get; init; }

    public required string Frequency { get; init; }

    public required int PaymentDay { get; init; }

    public required string BankAccountId { get; init; }
}

/// <summary>
/// The JSON reply of both <c>POST /payments</c> and <c>GET /payments/{reference}</c>. Everything is nullable because
/// we don't trust the other side to send it all; <c>PaymentServiceClient</c> checks what's missing.
/// </summary>
internal sealed record PaymentResponse
{
    public string? PaymentId { get; init; }

    public string? Reference { get; init; }

    public string? Status { get; init; }

    public string? ReasonCode { get; init; }
}

/// <summary>The <c>status</c> values the Payment Service sends that we act on. Anything else is treated as not final.</summary>
internal static class PaymentResponseStatuses
{
    public const string Succeeded = "Succeeded";
    public const string Failed = "Failed";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
}
