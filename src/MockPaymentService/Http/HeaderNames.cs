namespace MockPaymentService.Http;

/// <summary>HTTP header names the mock reads or writes.</summary>
internal static class HeaderNames
{
    /// <summary>Request header with the caller's idempotency key. Our service sends the instruction reference.</summary>
    public const string IdempotencyKey = "Idempotency-Key";

    /// <summary>The longest idempotency key accepted; a longer one gets 400.</summary>
    public const int IdempotencyKeyMaxLength = 128;
    /// <summary>
    /// Response header set to <c>true</c> when the answer is a stored result being repeated, not a new payment.
    /// </summary>
    public const string IdempotentReplayed = "Idempotent-Replayed";
    public const string IdempotentReplayedValue = "true";
}
