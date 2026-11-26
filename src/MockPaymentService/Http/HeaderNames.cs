namespace MockPaymentService.Http;

internal static class HeaderNames
{
    public const string IdempotencyKey = "Idempotency-Key";
    public const string IdempotentReplayed = "Idempotent-Replayed";
    public const string IdempotentReplayedValue = "true";
}
