using Microsoft.Extensions.Options;
using MockPaymentService.Behaviour;
using MockPaymentService.Configuration;

namespace MockPaymentService.Payments;

/// <summary>
/// Decides what happens to a <c>POST /payments</c>: repeat a stored result, refuse a reused key, or carry it out
/// using the next queued behaviour.
/// </summary>
internal sealed class PaymentSubmissionService(
    PaymentLedger ledger,
    BehaviourQueue behaviours,
    TimeProvider timeProvider,
    IOptions<MockBehaviourOptions> options,
    ILogger<PaymentSubmissionService> logger)
{
    /// <summary>
    /// Handles one submission. If the outcome says <see cref="SubmissionOutcome.AnswerLate"/>, waits
    /// <c>TimeoutDelay</c> before answering, so the caller times out.
    /// </summary>
    /// <remarks>Called by <c>PaymentEndpoints.SubmitAsync</c>.</remarks>
    public async Task<SubmissionOutcome> SubmitAsync(
        string idempotencyKey,
        SubmitPaymentRequest request,
        CancellationToken cancellationToken)
    {
        logger.LogInformation("Payment submission received for idempotency key {IdempotencyKey}", idempotencyKey);

        SubmissionOutcome outcome = await DecideAsync(idempotencyKey, request, cancellationToken);

        // The wait happens after the key lock is released, so a caller that timed out can retry
        // (and be answered from the ledger) while this answer is still being held back.
        if (outcome.AnswerLate)
        {
            TimeSpan delay = options.Value.TimeoutDelay;
            logger.LogInformation("Holding response for {IdempotencyKey} for {Delay} to simulate a timeout", idempotencyKey, delay);
            await Task.Delay(delay, timeProvider, cancellationToken);
        }

        logger.LogInformation("Payment submission for {IdempotencyKey} answered with {Outcome}", idempotencyKey, outcome.GetType().Name);
        return outcome;
    }

    /// <summary>
    /// Under the key's lock: records the request; if this key already has a result, repeats it (or refuses a
    /// different body); otherwise carries it out with the next queued behaviour.
    /// </summary>
    private async Task<SubmissionOutcome> DecideAsync(
        string idempotencyKey,
        SubmitPaymentRequest request,
        CancellationToken cancellationToken)
    {
        using IDisposable keyLock = await ledger.LockAsync(idempotencyKey, cancellationToken);
        PaymentEntry entry = ledger.RecordReceipt(idempotencyKey, request);

        // Seen before and already carried out: never pay twice. Same body gets the stored answer again; a
        // different body means one key is being used for two payments, which is refused.
        if (entry.Result is not null)
        {
            return entry.Request == request
                ? new SubmissionOutcome.Replayed(entry.Result)
                : new SubmissionOutcome.KeyReused();
        }

        BehaviourMode mode = behaviours.NextSubmitMode();
        logger.LogInformation("Executing payment {IdempotencyKey} with behaviour {Mode}", idempotencyKey, mode);

        return mode switch
        {
            BehaviourMode.Success => new SubmissionOutcome.Completed(ledger.RecordSuccess(idempotencyKey)),
            BehaviourMode.Reject => new SubmissionOutcome.Completed(ledger.RecordRejection(idempotencyKey, ReasonCodes.InvalidBankAccount)),
            // Refused at once; nothing carried out, so a later status check gets 404.
            BehaviourMode.Unavailable => new SubmissionOutcome.Unavailable(),
            // Nothing carried out, and the 503 comes late: the caller times out without knowing.
            BehaviourMode.Slow => new SubmissionOutcome.Unavailable { AnswerLate = true },
            // Paid, but the answer comes late: the caller times out (the P-12345 case).
            BehaviourMode.ProcessThenTimeout => new SubmissionOutcome.Completed(ledger.RecordSuccess(idempotencyKey)) { AnswerLate = true },
            _ => throw new InvalidOperationException($"Behaviour mode {mode} does not apply to payment submission."),
        };
    }
}
