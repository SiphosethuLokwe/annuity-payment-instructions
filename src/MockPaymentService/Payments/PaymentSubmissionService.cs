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
    /// Handles one submission. For the Slow and ProcessThenTimeout behaviours it then holds the answer for
    /// <c>TimeoutDelay</c>, so the caller times out.
    /// </summary>
    /// <remarks>Called by <c>PaymentEndpoints.SubmitAsync</c>.</remarks>
    public async Task<SubmissionOutcome> SubmitAsync(
        string idempotencyKey,
        SubmitPaymentRequest request,
        CancellationToken cancellationToken)
    {
        logger.LogInformation("Payment submission received for idempotency key {IdempotencyKey}", idempotencyKey);
        (SubmissionOutcome outcome, bool delayResponse) = await DecideAsync(idempotencyKey, request, cancellationToken);

        // The delay runs after the key lock is released, so a caller that timed out can retry
        // (and be answered from the ledger) while this response is still being held back.
        if (delayResponse)
        {
            TimeSpan delay = options.Value.TimeoutDelay;
            logger.LogInformation(
                "Holding response for {IdempotencyKey} for {Delay} to simulate a timeout", idempotencyKey, delay);
            await Task.Delay(delay, timeProvider, cancellationToken);
        }

        logger.LogInformation(
            "Payment submission for {IdempotencyKey} answered with {Outcome}", idempotencyKey, outcome.Kind);
        return outcome;
    }

    /// <summary>
    /// Under the key's lock: records the request; if this key already has a result, repeats it; otherwise carries
    /// it out with the next queued behaviour. Returns the outcome and whether to hold the answer back.
    /// </summary>
    private async Task<(SubmissionOutcome Outcome, bool DelayResponse)> DecideAsync(
        string idempotencyKey,
        SubmitPaymentRequest request,
        CancellationToken cancellationToken)
    {
        using IDisposable keyLock = await ledger.LockAsync(idempotencyKey, cancellationToken);
        PaymentEntry entry = ledger.RecordReceipt(idempotencyKey, request);
        // Seen before and already carried out: never pay twice, answer from the ledger.
        if (entry.Result is not null)
        {
            return (Replay(entry, request), false);
        }

        BehaviourMode mode = behaviours.NextSubmitMode();
        logger.LogInformation("Executing payment {IdempotencyKey} with behaviour {Mode}", idempotencyKey, mode);
        return mode switch
        {
            BehaviourMode.Success => (SubmissionOutcome.Completed(ledger.RecordSuccess(idempotencyKey)), false),
            BehaviourMode.Reject => (Reject(idempotencyKey), false),
            // Refused at once; nothing carried out, so a later status check gets 404.
            BehaviourMode.Unavailable => (SubmissionOutcome.Unavailable, false),
            // Nothing carried out, and the 503 comes late: the caller times out without knowing.
            BehaviourMode.Slow => (SubmissionOutcome.Unavailable, true),
            // Paid, but the answer comes late: the caller times out (the P-12345 case).
            BehaviourMode.ProcessThenTimeout => (SubmissionOutcome.Completed(ledger.RecordSuccess(idempotencyKey)), true),
            _ => throw new InvalidOperationException($"Behaviour mode {mode} does not apply to payment submission."),
        };
    }

    /// <summary>
    /// The key already has a result. Same body: return the stored result again, with no second payment.
    /// Different body: 422 <c>IDEMPOTENCY_KEY_REUSED</c>, because one key must never stand for two different payments.
    /// </summary>
    /// <remarks>
    /// The bodies are compared with record equality, so every field must match.
    /// </remarks>
    private SubmissionOutcome Replay(PaymentEntry entry, SubmitPaymentRequest request)
    {
        if (entry.Request != request)
        {
            logger.LogInformation(
                "Idempotency key {IdempotencyKey} reused with a different request body", entry.IdempotencyKey);
            return SubmissionOutcome.KeyReused;
        }

        logger.LogInformation("Replaying stored result for idempotency key {IdempotencyKey}", entry.IdempotencyKey);
        return SubmissionOutcome.Replayed(entry.Result!);
    }

    /// <summary>
    /// Carries out the payment as rejected with <c>INVALID_BANK_ACCOUNT</c>. Stored, so a replay or a status check
    /// gives the same answer.
    /// </summary>
    private SubmissionOutcome Reject(string idempotencyKey)
    {
        PaymentResult result = ledger.RecordRejection(idempotencyKey, ReasonCodes.InvalidBankAccount);
        logger.LogInformation(
            "Payment {IdempotencyKey} rejected with {ReasonCode}", idempotencyKey, ReasonCodes.InvalidBankAccount);
        return SubmissionOutcome.Completed(result);
    }
}
