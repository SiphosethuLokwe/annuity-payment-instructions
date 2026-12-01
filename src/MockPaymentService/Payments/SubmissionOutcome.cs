namespace MockPaymentService.Payments;

/// <summary>
/// What <see cref="PaymentSubmissionService"/> decided for one <c>POST /payments</c>. One small record per case, each
/// carrying only what that case needs; <c>PaymentEndpoints</c> turns it into the HTTP answer.
/// </summary>
/// <remarks>
/// This is the result pattern: the service says <i>what happened</i> and knows nothing about HTTP; the endpoint is the
/// one place that decides the status code. The private constructor means these four are the only cases.
/// </remarks>
internal abstract record SubmissionOutcome
{
    private SubmissionOutcome()
    {
    }

    /// <summary>
    /// Hold the answer back for <c>TimeoutDelay</c> so the caller times out first. Set by the Slow and
    /// ProcessThenTimeout behaviours.
    /// </summary>
    public bool AnswerLate { get; init; }

    /// <summary>Carried out now: succeeded (200) or rejected (422). The result is stored.</summary>
    public sealed record Completed(PaymentResult Result) : SubmissionOutcome;

    /// <summary>Already carried out earlier with the same key and body: the stored result again, not a second payment.</summary>
    public sealed record Replayed(PaymentResult Result) : SubmissionOutcome;

    /// <summary>The key was used before with a different body (422 <c>IDEMPOTENCY_KEY_REUSED</c>).</summary>
    public sealed record KeyReused : SubmissionOutcome;

    /// <summary>Simulated outage (503): nothing carried out, so a later status check gets 404.</summary>
    public sealed record Unavailable : SubmissionOutcome;
}
