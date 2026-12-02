namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;

/// <summary>HTTP header names the Payment Service expects.</summary>
public static class PaymentServiceHeaders
{
    /// <summary>Carries the instruction's reference, so the Payment Service pays a repeated request only once.</summary>
    public const string IdempotencyKey = "Idempotency-Key";
}
