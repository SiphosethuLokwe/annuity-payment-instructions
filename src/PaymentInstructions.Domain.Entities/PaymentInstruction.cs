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

    public bool IsFinal => Status is PaymentInstructionStatus.Succeeded or PaymentInstructionStatus.Failed or PaymentInstructionStatus.Cancelled;

    public IReadOnlyList<StatusTransition> RecordedTransitions => _recordedTransitions;

    public IReadOnlyList<StatusCheck> RecordedChecks => _recordedChecks;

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

    public void ClaimForSubmission(DateTime nowUtc, TimeSpan lease, string actor)
    {
        EnsureStatus(PaymentInstructionStatus.Submitting, PaymentInstructionStatus.Pending);

        SubmissionAttempts++;
        LeaseExpiresAtUtc = nowUtc + lease;
        MoveTo(PaymentInstructionStatus.Submitting, $"Submission attempt {SubmissionAttempts}", actor, nowUtc);
    }

    /// <summary>
    /// Restarts the lease just before the call, so it covers the call however long the batch took to reach this
    /// instruction. Taking back a lease that has already expired is safe only because the save checks RowVersion:
    /// if the reconciler has touched the row since it was claimed, the save fails and nothing is sent.
    /// </summary>
    public void RenewLease(DateTime nowUtc, TimeSpan lease)
    {
        EnsureStatus(PaymentInstructionStatus.Submitting, PaymentInstructionStatus.Submitting);

        LeaseExpiresAtUtc = nowUtc + lease;
        UpdatedAtUtc = nowUtc;
    }

    public void MarkSucceeded(string externalPaymentId, DateTime nowUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalPaymentId);
        EnsureStatus(PaymentInstructionStatus.Succeeded, PaymentInstructionStatus.Submitting, PaymentInstructionStatus.Unknown);

        ExternalPaymentId = externalPaymentId;
        LastErrorCode = null;
        LeaseExpiresAtUtc = null;
        MoveTo(PaymentInstructionStatus.Succeeded, "Payment Service confirmed the payment", actor, nowUtc);
    }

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

    public void MarkOutcomeUnknown(string errorCode, DateTime nowUtc, DateTime nextCheckAtUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        EnsureStatus(PaymentInstructionStatus.Unknown, PaymentInstructionStatus.Submitting);

        LastErrorCode = errorCode;
        LeaseExpiresAtUtc = null;
        NextAttemptAtUtc = nextCheckAtUtc;
        MoveTo(PaymentInstructionStatus.Unknown, $"Outcome unknown, status check scheduled: {errorCode}", actor, nowUtc);
    }

    public bool IsLeaseExpired(DateTime nowUtc) =>
        Status == PaymentInstructionStatus.Submitting && LeaseExpiresAtUtc is { } expiresAt && expiresAt < nowUtc;

    public void MarkLeaseExpired(DateTime nowUtc, string actor)
    {
        if (!IsLeaseExpired(nowUtc))
        {
            throw new DomainRuleException($"Payment instruction {Reference} does not have an expired lease.");
        }

        MarkOutcomeUnknown(LeaseExpiredErrorCode, nowUtc, nowUtc, actor);
    }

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

    /// <summary>Keeps a claimed row away from other workers while it is being processed, without a status change.</summary>
    public void Defer(DateTime untilUtc) => NextAttemptAtUtc = untilUtc;

    /// <summary>
    /// Operator decision: send again with the same reference (so the same Idempotency-Key). Attempts restart, so
    /// the normal limits apply again and a further failure comes back to a person, never an endless loop. Only
    /// safe once the operator has confirmed with the provider that it was not paid.
    /// </summary>
    public void ResendAfterReview(string reason, DateTime nowUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        EnsureStatus(PaymentInstructionStatus.Pending, PaymentInstructionStatus.ManualReview);

        SubmissionAttempts = 0;
        ReconciliationAttempts = 0;
        NextAttemptAtUtc = nowUtc;
        MoveTo(PaymentInstructionStatus.Pending, $"Manual review: resend. {reason}", actor, nowUtc);
    }

    /// <summary>Operator decision: the provider confirmed the payment (for example on its settlement report).</summary>
    public void MarkSucceededAfterReview(string externalPaymentId, string reason, DateTime nowUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalPaymentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        EnsureStatus(PaymentInstructionStatus.Succeeded, PaymentInstructionStatus.ManualReview);

        ExternalPaymentId = externalPaymentId;
        LastErrorCode = null;
        MoveTo(PaymentInstructionStatus.Succeeded, $"Manual review: confirmed paid. {reason}", actor, nowUtc);
    }

    /// <summary>Operator decision: this instruction will not be paid. Frees the annuity for a new instruction.</summary>
    public void CancelAfterReview(string reason, DateTime nowUtc, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        EnsureStatus(PaymentInstructionStatus.Cancelled, PaymentInstructionStatus.ManualReview);

        MoveTo(PaymentInstructionStatus.Cancelled, $"Manual review: cancelled. {reason}", actor, nowUtc);
    }

    public void ClearRecordedTransitions() => _recordedTransitions.Clear();

    public void ClearRecordedChecks() => _recordedChecks.Clear();

    private void EnsureStatus(PaymentInstructionStatus target, params PaymentInstructionStatus[] allowedFrom)
    {
        if (!allowedFrom.Contains(Status))
        {
            throw new InvalidStatusTransitionException(Reference, Status, target);
        }
    }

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
