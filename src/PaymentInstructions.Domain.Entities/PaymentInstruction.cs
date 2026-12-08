using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Exceptions;

namespace PaymentInstructions.Domain.Entities;

/// <summary>
/// A standing payment instruction for one annuity. Every status change goes through a method here,
/// increments <see cref="StatusVersion"/> and is recorded so the unit of work can write the audit row
/// and the outbox event in the same transaction.
/// </summary>
public sealed class PaymentInstruction
{
    public const string ReferencePrefix = "P-";
    public const string DefaultCurrency = "ZAR";
    public const int MinPaymentDay = 1;
    public const int MaxPaymentDay = 28;
    public const string LeaseExpiredErrorCode = "LEASE_EXPIRED";
    public const string MissingPaymentIdErrorCode = "MISSING_PAYMENT_ID";

    private readonly List<StatusTransition> _recordedTransitions = [];
    private readonly List<StatusCheck> _recordedChecks = [];

    /// <summary>
    /// Used only by EF Core when it loads a row from the database. Code must use <see cref="Create"/>,
    /// so a new instruction always passes the rules and starts with its first audit entry.
    /// </summary>
    private PaymentInstruction()
    {
    }

    public Guid Id { get; private set; }

    public string Reference { get; private set; } = default!;

    public Guid SourceEventId { get; private set; }

    public string AnnuityId { get; private set; } = default!;

    public string ClientId { get; private set; } = default!;

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = DefaultCurrency;

    public PaymentFrequency Frequency { get; private set; }

    public int PaymentDay { get; private set; }

    public string BankAccountId { get; private set; } = default!;

    public PaymentInstructionStatus Status { get; private set; }

    public int StatusVersion { get; private set; }

    public int SubmissionAttempts { get; private set; }

    public int ReconciliationAttempts { get; private set; }

    public DateTime NextAttemptAtUtc { get; private set; }

    public DateTime? LeaseExpiresAtUtc { get; private set; }

    public string? ExternalPaymentId { get; private set; }

    public string? LastErrorCode { get; private set; }

    /// <summary>W3C trace context from the activation, so submission and reconciliation join the same trace.</summary>
    public string? TraceParent { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>
    /// True once the payment flow is finished: Succeeded, Failed or Cancelled. No worker moves it out of these
    /// statuses; the one exception is an operator cancelling a Succeeded instruction (to CancelRequested). The
    /// annuity is free for a new instruction once it is Failed or Cancelled.
    /// </summary>
    public bool IsFinal => Status is PaymentInstructionStatus.Succeeded or PaymentInstructionStatus.Failed or PaymentInstructionStatus.Cancelled;

    /// <summary>
    /// The status changes made in memory since the last save, waiting to be written. On save,
    /// <c>PaymentInstructionsDbContext</c> turns each one into an audit row and an outbox event in the same
    /// transaction as the status change. Not a database column.
    /// </summary>
    public IReadOnlyList<StatusTransition> RecordedTransitions => _recordedTransitions;

    /// <summary>
    /// The inconclusive status checks made in memory since the last save, waiting to be written as
    /// <c>PaymentInstructionStatusCheck</c> rows. Not a database column.
    /// </summary>
    public IReadOnlyList<StatusCheck> RecordedChecks => _recordedChecks;

    /// <summary>
    /// Builds a new instruction from a valid activation event and puts it in <b>Pending</b>, due straight away.
    /// </summary>
    /// <remarks>
    /// Called by the inbox job (<c>CreateInstructionFromInboxHandler</c>). Throws <see cref="DomainRuleException"/>
    /// if the reference, amount or payment day breaks a rule, so a bad instruction can never be saved.
    /// </remarks>
    public static PaymentInstruction Create(NewPaymentInstruction details, DateTime nowUtc, string actor)
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentException.ThrowIfNullOrWhiteSpace(details.AnnuityId);
        ArgumentException.ThrowIfNullOrWhiteSpace(details.ClientId);
        ArgumentException.ThrowIfNullOrWhiteSpace(details.BankAccountId);

        if (!details.Reference.StartsWith(ReferencePrefix, StringComparison.Ordinal))
        {
            throw new DomainRuleException($"Reference must start with {ReferencePrefix}.");
        }

        if (details.Amount <= 0)
        {
            throw new DomainRuleException("Payment amount must be greater than zero.");
        }

        if (details.PaymentDay is < MinPaymentDay or > MaxPaymentDay)
        {
            throw new DomainRuleException($"Payment day must be between {MinPaymentDay} and {MaxPaymentDay}.");
        }

        PaymentInstruction instruction = new()
        {
            Id = details.Id,
            Reference = details.Reference,
            SourceEventId = details.SourceEventId,
            AnnuityId = details.AnnuityId,
            ClientId = details.ClientId,
            Amount = details.Amount,
            Frequency = details.Frequency,
            PaymentDay = details.PaymentDay,
            BankAccountId = details.BankAccountId,
            TraceParent = details.TraceParent,
            NextAttemptAtUtc = nowUtc,
            CreatedAtUtc = nowUtc,
        };

        instruction.MoveTo(PaymentInstructionStatus.Pending, "Created from activation event", actor, nowUtc);
        return instruction;
    }

    /// <summary>
    /// Pending to <b>Submitting</b>: this worker takes the instruction and is about to send it.
    /// Adds 1 to the submission attempts and writes a lease (now + lease time).
    /// </summary>
    /// <remarks>
    /// Called by the submit job (<c>SubmitDueInstructionsHandler</c>) inside the claim transaction. The lease says
    /// "mine until this time": if the worker dies, reconciliation finds the expired lease and checks with the
    /// Payment Service instead of sending again blindly.
    /// </remarks>
    public void ClaimForSubmission(DateTime nowUtc, TimeSpan lease, string actor)
    {
        EnsureStatus(PaymentInstructionStatus.Submitting, PaymentInstructionStatus.Pending);

        SubmissionAttempts++;
        LeaseExpiresAtUtc = nowUtc + lease;
        MoveTo(PaymentInstructionStatus.Submitting, $"Submission attempt {SubmissionAttempts}", actor, nowUtc);
    }

    /// <summary>
    /// Stays <b>Submitting</b>; only the lease is pushed forward. Restarts the lease just before the call, so it covers the call however long the batch took to reach this
    /// instruction. Taking back a lease that has already expired is safe only because the save checks RowVersion:
    /// if the reconciler has touched the row since it was claimed, the save fails and nothing is sent.
    /// </summary>
    /// <remarks>
    /// Called by the submit job just before each HTTP call. If the save that follows fails with a concurrency
    /// conflict, the log says "taken over by reconciliation before it was sent" and the instruction is not sent.
    /// </remarks>
    public void RenewLease(DateTime nowUtc, TimeSpan lease)
    {
        EnsureStatus(PaymentInstructionStatus.Submitting, PaymentInstructionStatus.Submitting);

        LeaseExpiresAtUtc = nowUtc + lease;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Submitting or Unknown to <b>Succeeded</b>: the Payment Service confirmed the payment and gave its payment id.
    /// Clears the lease and the last error. Final status.
    /// </summary>
    /// <remarks>
    /// Called by the submit job (the POST was accepted) and by reconciliation (the GET says it was paid).
    /// </remarks>
    public void MarkSucceeded(string externalPaymentId, DateTime nowUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalPaymentId);
        EnsureStatus(PaymentInstructionStatus.Succeeded, PaymentInstructionStatus.Submitting, PaymentInstructionStatus.Unknown);

        ExternalPaymentId = externalPaymentId;
        LastErrorCode = null;
        LeaseExpiresAtUtc = null;
        MoveTo(PaymentInstructionStatus.Succeeded, "Payment Service confirmed the payment", actor, nowUtc);
    }

    /// <summary>
    /// Submitting, Unknown or ManualReview to <b>Failed</b>: the Payment Service clearly refused it (for example
    /// a closed bank account). <paramref name="reasonCode"/> is kept in <see cref="LastErrorCode"/>. Final status.
    /// </summary>
    /// <remarks>
    /// Called by the submit job (400/422 from the POST) and by reconciliation (the GET says it failed).
    /// A retry would get the same answer, so it is not retried. The annuity is then free for a new instruction.
    /// </remarks>
    public void MarkFailed(string reasonCode, DateTime nowUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        EnsureStatus(
            PaymentInstructionStatus.Failed,
            PaymentInstructionStatus.Submitting,
            PaymentInstructionStatus.Unknown,
            PaymentInstructionStatus.ManualReview);

        LastErrorCode = reasonCode;
        LeaseExpiresAtUtc = null;
        MoveTo(PaymentInstructionStatus.Failed, $"Rejected: {reasonCode}", actor, nowUtc);
    }

    /// <summary>
    /// Submitting back to <b>Pending</b>, to try again at <paramref name="nextAttemptAtUtc"/>: the request
    /// <b>definitely did not reach</b> the Payment Service, or was turned away before it was processed
    /// (503, 429, 401/403, no token). Sending again is safe.
    /// </summary>
    /// <remarks>
    /// Called by the submit job. Once <see cref="SubmissionAttempts"/> reaches <paramref name="maxSubmissionAttempts"/>
    /// it goes to <b>ManualReview</b> instead, so it never retries forever.
    /// </remarks>
    public void MarkSubmissionTransientFailure(string errorCode, DateTime nowUtc, DateTime nextAttemptAtUtc, int maxSubmissionAttempts, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        EnsureStatus(PaymentInstructionStatus.Pending, PaymentInstructionStatus.Submitting);

        LastErrorCode = errorCode;
        LeaseExpiresAtUtc = null;

        if (SubmissionAttempts >= maxSubmissionAttempts)
        {
            MoveTo(PaymentInstructionStatus.ManualReview, $"Submission attempts exhausted ({SubmissionAttempts}): {errorCode}", actor, nowUtc);
            return;
        }

        NextAttemptAtUtc = nextAttemptAtUtc;
        MoveTo(PaymentInstructionStatus.Pending, $"Temporary failure, retry scheduled: {errorCode}", actor, nowUtc);
    }

    /// <summary>
    /// Submitting to <b>Unknown</b>: we <b>don't know</b> if the Payment Service took the payment (timeout, dropped
    /// connection, 500, 409). It must not be resent; reconciliation asks the Payment Service at
    /// <paramref name="nextCheckAtUtc"/>.
    /// </summary>
    /// <remarks>
    /// Called by the submit job, and by <see cref="MarkLeaseExpired"/> when a worker died mid-send.
    /// This is the P-12345 case from the brief.
    /// </remarks>
    public void MarkOutcomeUnknown(string errorCode, DateTime nowUtc, DateTime nextCheckAtUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        EnsureStatus(PaymentInstructionStatus.Unknown, PaymentInstructionStatus.Submitting);

        LastErrorCode = errorCode;
        LeaseExpiresAtUtc = null;
        NextAttemptAtUtc = nextCheckAtUtc;
        MoveTo(PaymentInstructionStatus.Unknown, $"Outcome unknown, status check scheduled: {errorCode}", actor, nowUtc);
    }

    /// <summary>
    /// True if the instruction is still Submitting but its lease time has passed: the worker that claimed it
    /// most likely crashed or hung. Used by reconciliation to find stuck instructions.
    /// </summary>
    public bool IsLeaseExpired(DateTime nowUtc) =>
        Status == PaymentInstructionStatus.Submitting && LeaseExpiresAtUtc is { } expiresAt && expiresAt < nowUtc;

    /// <summary>
    /// Submitting (with an expired lease) to <b>Unknown</b>, due for a status check now. Reason code
    /// <c>LEASE_EXPIRED</c>.
    /// </summary>
    /// <remarks>
    /// Called by reconciliation (<c>ReconcileInstructionsHandler</c>) when it claims a stuck instruction. The worker
    /// may have sent the request before it died, so we treat the outcome as unknown and ask, rather than resend.
    /// </remarks>
    public void MarkLeaseExpired(DateTime nowUtc, string actor)
    {
        if (!IsLeaseExpired(nowUtc))
        {
            throw new DomainRuleException($"Payment instruction {Reference} does not have an expired lease.");
        }

        MarkOutcomeUnknown(LeaseExpiredErrorCode, nowUtc, nowUtc, actor);
    }

    /// <summary>
    /// Unknown back to <b>Pending</b>, due now: the status check got a 404, so the Payment Service never received
    /// it. It is safe to send again with the same reference (the same Idempotency-Key).
    /// </summary>
    /// <remarks>
    /// Called by reconciliation. Goes to <b>ManualReview</b> instead if the submission attempts are used up.
    /// </remarks>
    public void MarkNotReceivedByPaymentService(DateTime nowUtc, int maxSubmissionAttempts, string actor)
    {
        EnsureStatus(PaymentInstructionStatus.Pending, PaymentInstructionStatus.Unknown);

        if (SubmissionAttempts >= maxSubmissionAttempts)
        {
            MoveTo(PaymentInstructionStatus.ManualReview, $"Not received by the Payment Service and submission attempts exhausted ({SubmissionAttempts})", actor, nowUtc);
            return;
        }

        NextAttemptAtUtc = nowUtc;
        MoveTo(PaymentInstructionStatus.Pending, "Not received by the Payment Service; safe to resend with the same reference", actor, nowUtc);
    }

    /// <summary>
    /// Stays <b>Unknown</b>: the status check gave no clear answer (Payment Service down, timeout, no token, or
    /// "paid" without a payment id). Adds 1 to <see cref="ReconciliationAttempts"/>, records the check and schedules
    /// the next one at <paramref name="nextCheckAtUtc"/>.
    /// </summary>
    /// <remarks>
    /// Called by reconciliation. No status change, so no audit row or event: the check is written to
    /// <c>PaymentInstructionStatusCheck</c> instead. After <paramref name="maxReconciliationAttempts"/> checks it
    /// goes to <b>ManualReview</b> so a person decides.
    /// </remarks>
    public void MarkReconciliationInconclusive(string errorCode, DateTime nowUtc, DateTime nextCheckAtUtc, int maxReconciliationAttempts, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        EnsureStatus(PaymentInstructionStatus.Unknown, PaymentInstructionStatus.Unknown);

        ReconciliationAttempts++;
        LastErrorCode = errorCode;
        _recordedChecks.Add(new StatusCheck
        {
            Attempt = ReconciliationAttempts,
            OutcomeCode = errorCode,
            Actor = actor,
            CheckedAtUtc = nowUtc,
        });

        if (ReconciliationAttempts >= maxReconciliationAttempts)
        {
            MoveTo(PaymentInstructionStatus.ManualReview, $"Status check attempts exhausted ({ReconciliationAttempts}): {errorCode}", actor, nowUtc);
            return;
        }

        NextAttemptAtUtc = nextCheckAtUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// "Don't pick me up again until <paramref name="untilUtc"/>." Pushes <see cref="NextAttemptAtUtc"/> forward
    /// without changing the status, so a claimed row is hidden from other workers while this one works on it.
    /// </summary>
    /// <remarks>
    /// Called by reconciliation when it claims a batch (now + <c>ClaimDuration</c>, 30 s). The claim transaction
    /// commits before the slow HTTP status checks, so the row lock is gone by then; this date is what stops another
    /// copy of the service taking the same row. If the worker crashes, the row simply becomes due again after 30 s.
    /// If the check finishes, the method it calls sets the real next time.
    /// </remarks>
    public void Defer(DateTime untilUtc) => NextAttemptAtUtc = untilUtc;

    /// <summary>
    /// ManualReview to <b>Pending</b>. Operator decision: send again with the same reference (so the same Idempotency-Key). Attempts restart, so
    /// the normal limits apply again and a further failure comes back to a person, never an endless loop. Only
    /// safe once the operator has confirmed with the provider that it was not paid.
    /// </summary>
    /// <remarks>Called by the review API (<c>ResolveManualReviewHandler</c>).</remarks>
    public void ResendAfterReview(string reason, DateTime nowUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        EnsureStatus(PaymentInstructionStatus.Pending, PaymentInstructionStatus.ManualReview);

        SubmissionAttempts = 0;
        ReconciliationAttempts = 0;
        NextAttemptAtUtc = nowUtc;
        MoveTo(PaymentInstructionStatus.Pending, $"Manual review: resend. {reason}", actor, nowUtc);
    }

    /// <summary>
    /// ManualReview to <b>Succeeded</b>. Operator decision: the provider confirmed the payment (for example on its
    /// settlement report), and the operator enters the provider's payment id.
    /// </summary>
    /// <remarks>Called by the review API (<c>ResolveManualReviewHandler</c>).</remarks>
    public void MarkSucceededAfterReview(string externalPaymentId, string reason, DateTime nowUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalPaymentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        EnsureStatus(PaymentInstructionStatus.Succeeded, PaymentInstructionStatus.ManualReview);

        ExternalPaymentId = externalPaymentId;
        LastErrorCode = null;
        MoveTo(PaymentInstructionStatus.Succeeded, $"Manual review: confirmed paid. {reason}", actor, nowUtc);
    }

    /// <summary>
    /// ManualReview to <b>Cancelled</b>. Operator decision: this instruction will not be paid. Frees the annuity
    /// for a new instruction. Final status. If the Payment Service accepted it (it has a payment id, so it got here
    /// from a cancel that ran out of attempts), it goes to <b>CancelRequested</b> instead: it may still be live there.
    /// </summary>
    /// <remarks>Called by the review API (<c>ResolveManualReviewHandler</c>).</remarks>
    public void CancelAfterReview(string reason, DateTime nowUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        EnsureStatus(PaymentInstructionStatus.Cancelled, PaymentInstructionStatus.ManualReview);

        if (IsAcceptedByPaymentService)
        {
            RequestCancelAtPaymentService(reason, actor, nowUtc);
            return;
        }

        MoveTo(PaymentInstructionStatus.Cancelled, $"Manual review: cancelled. {reason}", actor, nowUtc);
    }

    /// <summary>
    /// An operator withdraws the instruction, usually to correct it (amounts and bank details can't be amended).
    /// Pending or ManualReview go straight to <b>Cancelled</b>: nothing is live at the Payment Service (for
    /// ManualReview, a person has checked). Succeeded, or ManualReview left by a cancel that ran out of attempts, goes
    /// to <b>CancelRequested</b>: it is or may be live there, so reconciliation must get the Payment Service to cancel
    /// it first, and it keeps holding the annuity until then.
    /// </summary>
    /// <remarks>
    /// Called by the cancel API (<c>CancelInstructionHandler</c>). Submitting and Unknown are refused: they may have
    /// been paid and we don't know yet, so wait until they settle. A worker that changes the row first makes this
    /// save fail on <c>RowVersion</c>, so a cancel never overwrites a send.
    /// </remarks>
    public void Cancel(string reason, DateTime nowUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status == PaymentInstructionStatus.Succeeded || (Status == PaymentInstructionStatus.ManualReview && IsAcceptedByPaymentService))
        {
            RequestCancelAtPaymentService(reason, actor, nowUtc);
            return;
        }

        EnsureStatus(PaymentInstructionStatus.Cancelled, PaymentInstructionStatus.Pending, PaymentInstructionStatus.ManualReview);
        MoveTo(PaymentInstructionStatus.Cancelled, $"Cancelled by operator. {reason}", actor, nowUtc);
    }

    /// <summary>
    /// CancelRequested to <b>Cancelled</b>: the Payment Service confirmed the cancel, so it will make no more
    /// payments for this reference. Frees the annuity for the corrected instruction. Final status.
    /// </summary>
    /// <remarks>Called by reconciliation (<c>ReconcileInstructionsHandler</c>).</remarks>
    public void MarkCancelledByPaymentService(DateTime nowUtc, string actor)
    {
        EnsureStatus(PaymentInstructionStatus.Cancelled, PaymentInstructionStatus.CancelRequested);

        LastErrorCode = null;
        MoveTo(PaymentInstructionStatus.Cancelled, "Cancel confirmed by the Payment Service", actor, nowUtc);
    }

    /// <summary>
    /// CancelRequested back to <b>Succeeded</b>: the Payment Service refused to cancel (for example the payment run
    /// has started, or it was never live there). The instruction is still live, so it keeps the annuity; the refusal
    /// is on the audit row and in <see cref="LastErrorCode"/> for the operator.
    /// </summary>
    /// <remarks>Called by reconciliation (<c>ReconcileInstructionsHandler</c>).</remarks>
    public void MarkCancelRefusedByPaymentService(string reasonCode, DateTime nowUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        EnsureStatus(PaymentInstructionStatus.Succeeded, PaymentInstructionStatus.CancelRequested);

        LastErrorCode = reasonCode;
        MoveTo(PaymentInstructionStatus.Succeeded, $"Cancel refused by the Payment Service: {reasonCode}", actor, nowUtc);
    }

    /// <summary>
    /// CancelRequested to <b>Cancelled</b>: the Payment Service has no live payment under this reference (404, or it
    /// says the payment was rejected there). That contradicts our record, so the code is kept in
    /// <see cref="LastErrorCode"/> for someone to look into, but nothing can be paid by it, so the annuity is freed.
    /// </summary>
    /// <remarks>Called by reconciliation, which also logs it as an error.</remarks>
    public void MarkNotLiveAtPaymentService(string code, DateTime nowUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        EnsureStatus(PaymentInstructionStatus.Cancelled, PaymentInstructionStatus.CancelRequested);

        LastErrorCode = code;
        MoveTo(PaymentInstructionStatus.Cancelled, $"Not live at the Payment Service ({code}); cancelled", actor, nowUtc);
    }

    /// <summary>
    /// Stays <b>CancelRequested</b>: the cancel call gave no clear answer (timeout, 503, no token). Adds 1 to
    /// <see cref="ReconciliationAttempts"/>, records the attempt and schedules the next at <paramref name="nextAttemptAtUtc"/>.
    /// </summary>
    /// <remarks>
    /// Called by reconciliation. Unlike a payment, a cancel is idempotent (cancelling twice leaves it cancelled), so
    /// it is simply sent again. After <paramref name="maxAttempts"/> tries it goes to <b>ManualReview</b>.
    /// </remarks>
    public void MarkCancelInconclusive(string errorCode, DateTime nowUtc, DateTime nextAttemptAtUtc, int maxAttempts, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        EnsureStatus(PaymentInstructionStatus.CancelRequested, PaymentInstructionStatus.CancelRequested);

        ReconciliationAttempts++;
        LastErrorCode = errorCode;
        _recordedChecks.Add(new StatusCheck
        {
            Attempt = ReconciliationAttempts,
            OutcomeCode = errorCode,
            Actor = actor,
            CheckedAtUtc = nowUtc,
        });

        if (ReconciliationAttempts >= maxAttempts)
        {
            MoveTo(PaymentInstructionStatus.ManualReview, $"Cancel attempts exhausted ({ReconciliationAttempts}): {errorCode}", actor, nowUtc);
            return;
        }

        NextAttemptAtUtc = nextAttemptAtUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// True once the Payment Service accepted the instruction (it gave a payment id). Such an instruction may be live
    /// there, so it can only be cancelled through the Payment Service.
    /// </summary>
    private bool IsAcceptedByPaymentService => ExternalPaymentId is not null;

    /// <summary>
    /// To <b>CancelRequested</b>: reconciliation is due now and asks the Payment Service to cancel. Fresh attempts.
    /// </summary>
    private void RequestCancelAtPaymentService(string reason, string actor, DateTime nowUtc)
    {
        ReconciliationAttempts = 0;
        NextAttemptAtUtc = nowUtc;
        LastErrorCode = null;
        MoveTo(PaymentInstructionStatus.CancelRequested, $"Cancel requested: {reason}", actor, nowUtc);
    }

    /// <summary>
    /// Empties <see cref="RecordedTransitions"/> after they have been saved.
    /// </summary>
    /// <remarks>
    /// Called only by <c>PaymentInstructionsDbContext.SaveChangesAsync</c>, <b>after</b> the save succeeds.
    /// Without it, the next save of the same object (for example the outcome save after the lease save) would
    /// write the same audit rows and outbox events a second time. If the save fails, they are kept, so nothing is
    /// lost.
    /// </remarks>
    public void ClearRecordedTransitions() => _recordedTransitions.Clear();

    /// <summary>
    /// Empties <see cref="RecordedChecks"/> after they have been saved, for the same reason as
    /// <see cref="ClearRecordedTransitions"/>: so a later save doesn't write the same status-check rows again.
    /// </summary>
    /// <remarks>Called only by <c>PaymentInstructionsDbContext.SaveChangesAsync</c>, after the save succeeds.</remarks>
    public void ClearRecordedChecks() => _recordedChecks.Clear();

    /// <summary>
    /// The guard on every status change: throws <see cref="InvalidStatusTransitionException"/> unless the current
    /// status is one of <paramref name="allowedFrom"/>. <paramref name="target"/> is only used in the error message.
    /// </summary>
    /// <remarks>
    /// This is where "which status can move to which" is enforced. Each public method lists its own allowed
    /// starting statuses in its first line.
    /// </remarks>
    private void EnsureStatus(PaymentInstructionStatus target, params PaymentInstructionStatus[] allowedFrom)
    {
        if (!allowedFrom.Contains(Status))
        {
            throw new InvalidStatusTransitionException(Reference, Status, target);
        }
    }

    /// <summary>
    /// The one place the status actually changes. Sets the new status, adds 1 to <see cref="StatusVersion"/> and
    /// records a <see cref="StatusTransition"/> (from, to, reason, who, when) for the audit row and the outbox event.
    /// </summary>
    /// <remarks>
    /// <c>From</c> is null for the very first transition (version 0), which is the instruction being created.
    /// Always called after <see cref="EnsureStatus"/> has passed.
    /// </remarks>
    private void MoveTo(PaymentInstructionStatus to, string reason, string actor, DateTime nowUtc)
    {
        PaymentInstructionStatus? from = StatusVersion == 0 ? null : Status;

        Status = to;
        StatusVersion++;
        UpdatedAtUtc = nowUtc;

        _recordedTransitions.Add(new StatusTransition
        {
            From = from,
            To = to,
            StatusVersion = StatusVersion,
            Reason = reason,
            Actor = actor,
            OccurredAtUtc = nowUtc,
        });
    }
}
