using Microsoft.Extensions.Options;
using MockPaymentService.Behaviour;
using MockPaymentService.Configuration;

namespace MockPaymentService.Payments;

internal sealed class PaymentSubmissionService(
    PaymentLedger ledger,
    BehaviourQueue behaviours,
    TimeProvider timeProvider,
    IOptions<MockBehaviourOptions> options,
    ILogger<PaymentSubmissionService> logger)
{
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

    private async Task<(SubmissionOutcome Outcome, bool DelayResponse)> DecideAsync(
        string idempotencyKey,
        SubmitPaymentRequest request,
        CancellationToken cancellationToken)
    {
        using IDisposable keyLock = await ledger.LockAsync(idempotencyKey, cancellationToken);
        PaymentEntry entry = ledger.RecordReceipt(idempotencyKey, request);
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
            BehaviourMode.Unavailable => (SubmissionOutcome.Unavailable, false),
            BehaviourMode.Slow => (SubmissionOutcome.Unavailable, true),
            BehaviourMode.ProcessThenTimeout => (SubmissionOutcome.Completed(ledger.RecordSuccess(idempotencyKey)), true),
            _ => throw new InvalidOperationException($"Behaviour mode {mode} does not apply to payment submission."),
        };
    }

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

    private SubmissionOutcome Reject(string idempotencyKey)
    {
        PaymentResult result = ledger.RecordRejection(idempotencyKey, ReasonCodes.InvalidBankAccount);
        logger.LogInformation(
            "Payment {IdempotencyKey} rejected with {ReasonCode}", idempotencyKey, ReasonCodes.InvalidBankAccount);
        return SubmissionOutcome.Completed(result);
    }
}
