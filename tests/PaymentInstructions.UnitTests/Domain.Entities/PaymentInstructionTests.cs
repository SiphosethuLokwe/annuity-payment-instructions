using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Exceptions;

namespace PaymentInstructions.UnitTests.Domain.Entities;

/// <summary>
/// Unit tests for the <see cref="PaymentInstruction"/> entity: the state machine.
/// </summary>
/// <remarks>
/// Each status change is allowed only from the right statuses (others throw), changes the version and records a
/// transition for the audit and the event. Covers creation rules, claim and lease, every outcome, the attempt limits
/// that lead to ManualReview, the operator decisions, and the full timeout story.
/// </remarks>
public sealed class PaymentInstructionTests
{
    private const string Actor = "test";
    private const int MaxSubmissionAttempts = 3;
    private const int MaxReconciliationAttempts = 2;
    private static readonly DateTime Now = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);
    /// <summary>
    /// The submission lease used in these tests: 30 s.
    /// </summary>
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);

    [Fact]
    public void Create_ValidDetails_StartsPendingAtVersionOneAndRecordsCreation()
    {
        PaymentInstruction instruction = NewInstruction();

        Assert.Equal(PaymentInstructionStatus.Pending, instruction.Status);
        Assert.Equal(1, instruction.StatusVersion);
        Assert.Equal(Now, instruction.NextAttemptAtUtc);
        Assert.Equal("ZAR", instruction.Currency);
        StatusTransition transition = Assert.Single(instruction.RecordedTransitions);
        Assert.Null(transition.From);
        Assert.Equal(PaymentInstructionStatus.Pending, transition.To);
        Assert.Equal(1, transition.StatusVersion);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_NonPositiveAmount_Throws(decimal amount)
    {
        Assert.Throws<DomainRuleException>(() => NewInstruction(amount: amount));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(29)]
    public void Create_PaymentDayOutsideOneToTwentyEight_Throws(int paymentDay)
    {
        Assert.Throws<DomainRuleException>(() => NewInstruction(paymentDay: paymentDay));
    }

    [Fact]
    public void Create_ReferenceWithoutPrefix_Throws()
    {
        Assert.Throws<DomainRuleException>(() => NewInstruction(reference: "12345"));
    }

    [Fact]
    public void ClaimForSubmission_Pending_BecomesSubmittingWithLeaseAndCountsAttempt()
    {
        PaymentInstruction instruction = NewInstruction();

        instruction.ClaimForSubmission(Now, Lease, Actor);

        Assert.Equal(PaymentInstructionStatus.Submitting, instruction.Status);
        Assert.Equal(1, instruction.SubmissionAttempts);
        Assert.Equal(Now + Lease, instruction.LeaseExpiresAtUtc);
        Assert.Equal(2, instruction.StatusVersion);
    }

    [Fact]
    public void ClaimForSubmission_NotPending_Throws()
    {
        PaymentInstruction instruction = Submitting();

        Assert.Throws<InvalidStatusTransitionException>(() => instruction.ClaimForSubmission(Now, Lease, Actor));
    }

    [Fact]
    public void MarkSucceeded_Submitting_StoresExternalIdAndClearsLease()
    {
        PaymentInstruction instruction = Submitting();

        instruction.MarkSucceeded("PAY-889", Now, Actor);

        Assert.Equal(PaymentInstructionStatus.Succeeded, instruction.Status);
        Assert.Equal("PAY-889", instruction.ExternalPaymentId);
        Assert.Null(instruction.LeaseExpiresAtUtc);
    }

    [Fact]
    public void MarkSucceeded_Unknown_BecomesSucceeded()
    {
        PaymentInstruction instruction = Unknown();

        instruction.MarkSucceeded("PAY-889", Now, Actor);

        Assert.Equal(PaymentInstructionStatus.Succeeded, instruction.Status);
    }

    [Fact]
    public void MarkSucceeded_Pending_Throws()
    {
        PaymentInstruction instruction = NewInstruction();

        Assert.Throws<InvalidStatusTransitionException>(() => instruction.MarkSucceeded("PAY-1", Now, Actor));
    }

    [Fact]
    public void MarkFailed_Submitting_IsFinalWithReason()
    {
        PaymentInstruction instruction = Submitting();

        instruction.MarkFailed("INVALID_BANK_ACCOUNT", Now, Actor);

        Assert.Equal(PaymentInstructionStatus.Failed, instruction.Status);
        Assert.Equal("INVALID_BANK_ACCOUNT", instruction.LastErrorCode);
        Assert.True(instruction.IsFinal);
    }

    [Fact]
    public void MarkFailed_Succeeded_Throws()
    {
        PaymentInstruction instruction = Submitting();
        instruction.MarkSucceeded("PAY-1", Now, Actor);

        Assert.Throws<InvalidStatusTransitionException>(() => instruction.MarkFailed("X", Now, Actor));
    }

    [Fact]
    public void MarkSubmissionTransientFailure_AttemptsLeft_ReturnsToPendingAtNextAttempt()
    {
        PaymentInstruction instruction = Submitting();
        DateTime next = Now.AddSeconds(20);

        instruction.MarkSubmissionTransientFailure("HTTP_503", Now, next, MaxSubmissionAttempts, Actor);

        Assert.Equal(PaymentInstructionStatus.Pending, instruction.Status);
        Assert.Equal(next, instruction.NextAttemptAtUtc);
        Assert.Equal("HTTP_503", instruction.LastErrorCode);
        Assert.Null(instruction.LeaseExpiresAtUtc);
    }

    [Fact]
    public void MarkSubmissionTransientFailure_AttemptsExhausted_GoesToManualReview()
    {
        PaymentInstruction instruction = NewInstruction();
        for (int attempt = 1; attempt < MaxSubmissionAttempts; attempt++)
        {
            instruction.ClaimForSubmission(Now, Lease, Actor);
            instruction.MarkSubmissionTransientFailure("HTTP_503", Now, Now, MaxSubmissionAttempts, Actor);
        }

        instruction.ClaimForSubmission(Now, Lease, Actor);
        instruction.MarkSubmissionTransientFailure("HTTP_503", Now, Now, MaxSubmissionAttempts, Actor);

        Assert.Equal(PaymentInstructionStatus.ManualReview, instruction.Status);
        Assert.Equal(MaxSubmissionAttempts, instruction.SubmissionAttempts);
    }

    [Fact]
    public void MarkOutcomeUnknown_Submitting_BecomesUnknownAndSchedulesCheck()
    {
        PaymentInstruction instruction = Submitting();
        DateTime next = Now.AddSeconds(10);

        instruction.MarkOutcomeUnknown("TIMEOUT", Now, next, Actor);

        Assert.Equal(PaymentInstructionStatus.Unknown, instruction.Status);
        Assert.Equal(next, instruction.NextAttemptAtUtc);
        Assert.Equal("TIMEOUT", instruction.LastErrorCode);
    }

    [Fact]
    public void MarkOutcomeUnknown_Pending_Throws()
    {
        PaymentInstruction instruction = NewInstruction();

        Assert.Throws<InvalidStatusTransitionException>(() => instruction.MarkOutcomeUnknown("TIMEOUT", Now, Now, Actor));
    }

    [Fact]
    public void IsLeaseExpired_SubmittingPastLease_IsTrue()
    {
        PaymentInstruction instruction = Submitting();

        Assert.True(instruction.IsLeaseExpired(Now + Lease + TimeSpan.FromSeconds(1)));
        Assert.False(instruction.IsLeaseExpired(Now));
    }

    [Fact]
    public void MarkLeaseExpired_ExpiredSubmitting_BecomesUnknownDueNow()
    {
        PaymentInstruction instruction = Submitting();
        DateTime later = Now + Lease + TimeSpan.FromSeconds(1);

        instruction.MarkLeaseExpired(later, Actor);

        Assert.Equal(PaymentInstructionStatus.Unknown, instruction.Status);
        Assert.Equal(later, instruction.NextAttemptAtUtc);
        Assert.Equal(PaymentInstruction.LeaseExpiredErrorCode, instruction.LastErrorCode);
    }

    [Fact]
    public void MarkLeaseExpired_LeaseStillValid_Throws()
    {
        PaymentInstruction instruction = Submitting();

        Assert.Throws<DomainRuleException>(() => instruction.MarkLeaseExpired(Now, Actor));
    }

    [Fact]
    public void MarkNotReceivedByPaymentService_AttemptsLeft_ReturnsToPendingDueNow()
    {
        PaymentInstruction instruction = Unknown();

        instruction.MarkNotReceivedByPaymentService(Now, MaxSubmissionAttempts, Actor);

        Assert.Equal(PaymentInstructionStatus.Pending, instruction.Status);
        Assert.Equal(Now, instruction.NextAttemptAtUtc);
    }

    [Fact]
    public void MarkNotReceivedByPaymentService_AttemptsExhausted_GoesToManualReview()
    {
        PaymentInstruction instruction = Unknown();

        instruction.MarkNotReceivedByPaymentService(Now, maxSubmissionAttempts: 1, Actor);

        Assert.Equal(PaymentInstructionStatus.ManualReview, instruction.Status);
    }

    /// <summary>
    /// An inconclusive check is not a status change, so the version doesn't move and no transition (audit row or
    /// event) is recorded.
    /// </summary>
    [Fact]
    public void MarkReconciliationInconclusive_AttemptsLeft_StaysUnknownWithoutNewVersion()
    {
        PaymentInstruction instruction = Unknown();
        int versionBefore = instruction.StatusVersion;
        DateTime next = Now.AddSeconds(40);

        instruction.MarkReconciliationInconclusive("HTTP_503", Now, next, MaxReconciliationAttempts, Actor);

        Assert.Equal(PaymentInstructionStatus.Unknown, instruction.Status);
        Assert.Equal(1, instruction.ReconciliationAttempts);
        Assert.Equal(next, instruction.NextAttemptAtUtc);
        Assert.Equal(versionBefore, instruction.StatusVersion);
    }

    [Fact]
    public void MarkReconciliationInconclusive_AttemptsExhausted_GoesToManualReview()
    {
        PaymentInstruction instruction = Unknown();

        instruction.MarkReconciliationInconclusive("HTTP_503", Now, Now, MaxReconciliationAttempts, Actor);
        instruction.MarkReconciliationInconclusive("HTTP_503", Now, Now, MaxReconciliationAttempts, Actor);

        Assert.Equal(PaymentInstructionStatus.ManualReview, instruction.Status);
        Assert.Equal(MaxReconciliationAttempts, instruction.ReconciliationAttempts);
    }

    [Fact]
    public void MarkReconciliationInconclusive_AttemptsLeft_RecordsTheCheckForTheAuditTrail()
    {
        PaymentInstruction instruction = Unknown();

        instruction.MarkReconciliationInconclusive("HTTP_503", Now, Now.AddSeconds(40), MaxReconciliationAttempts, Actor);

        StatusCheck check = Assert.Single(instruction.RecordedChecks);
        Assert.Equal(1, check.Attempt);
        Assert.Equal("HTTP_503", check.OutcomeCode);
        Assert.Equal(Actor, check.Actor);
        Assert.Equal(Now, check.CheckedAtUtc);
    }

    /// <summary>
    /// The last check, the one that sends it to ManualReview, is recorded too, so the history of checks is complete.
    /// </summary>
    [Fact]
    public void MarkReconciliationInconclusive_AttemptsExhausted_RecordsEveryCheckIncludingTheLast()
    {
        PaymentInstruction instruction = Unknown();

        instruction.MarkReconciliationInconclusive("HTTP_503", Now, Now, MaxReconciliationAttempts, Actor);
        instruction.MarkReconciliationInconclusive("TIMEOUT", Now, Now, MaxReconciliationAttempts, Actor);

        Assert.Equal([1, 2], instruction.RecordedChecks.Select(c => c.Attempt));
        Assert.Equal(["HTTP_503", "TIMEOUT"], instruction.RecordedChecks.Select(c => c.OutcomeCode));
    }

    /// <summary>
    /// After a save the recorded checks are cleared, so the next save doesn't write them again.
    /// </summary>
    [Fact]
    public void ClearRecordedChecks_AfterASave_ForgetsTheChecks()
    {
        PaymentInstruction instruction = Unknown();
        instruction.MarkReconciliationInconclusive("HTTP_503", Now, Now, MaxReconciliationAttempts, Actor);

        instruction.ClearRecordedChecks();

        Assert.Empty(instruction.RecordedChecks);
    }

    /// <summary>
    /// Renewing the lease just before the call resets it to now + 30 s without a status change, version change or
    /// audit row.
    /// </summary>
    [Fact]
    public void RenewLease_Submitting_ExtendsTheLeaseFromNowWithoutAStatusChange()
    {
        PaymentInstruction instruction = NewInstruction();
        instruction.ClaimForSubmission(Now, Lease, Actor);
        int versionBefore = instruction.StatusVersion;

        instruction.RenewLease(Now.AddSeconds(25), Lease);

        Assert.Equal(Now.AddSeconds(25) + Lease, instruction.LeaseExpiresAtUtc);
        Assert.Equal(versionBefore, instruction.StatusVersion);
        Assert.Equal(PaymentInstructionStatus.Submitting, instruction.Status);
    }

    [Fact]
    public void RenewLease_NotSubmitting_Throws()
    {
        PaymentInstruction instruction = NewInstruction();

        Assert.Throws<InvalidStatusTransitionException>(() => instruction.RenewLease(Now, Lease));
    }

    /// <summary>
    /// An operator's Resend keeps the same reference (so the same idempotency key) and resets the attempt counts, so
    /// the normal limits apply again.
    /// </summary>
    [Fact]
    public void ResendAfterReview_InManualReview_ReturnsToPendingWithTheSameReferenceAndFreshAttempts()
    {
        PaymentInstruction instruction = InManualReview();

        instruction.ResendAfterReview("Provider confirmed it never received P-12345", Now.AddHours(1), "operator:ops-console");

        Assert.Equal(PaymentInstructionStatus.Pending, instruction.Status);
        Assert.Equal("P-12345", instruction.Reference);
        Assert.Equal(0, instruction.SubmissionAttempts);
        Assert.Equal(0, instruction.ReconciliationAttempts);
        Assert.Equal(Now.AddHours(1), instruction.NextAttemptAtUtc);
        StatusTransition last = instruction.RecordedTransitions[^1];
        Assert.Equal(PaymentInstructionStatus.ManualReview, last.From);
        Assert.Equal("operator:ops-console", last.Actor);
        Assert.Contains("Provider confirmed it never received P-12345", last.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void MarkSucceededAfterReview_InManualReview_StoresThePaymentIdAndIsFinal()
    {
        PaymentInstruction instruction = InManualReview();

        instruction.MarkSucceededAfterReview("PAY-889", "Settlement report shows PAY-889", Now, "operator:ops-console");

        Assert.Equal(PaymentInstructionStatus.Succeeded, instruction.Status);
        Assert.Equal("PAY-889", instruction.ExternalPaymentId);
        Assert.Null(instruction.LastErrorCode);
        Assert.True(instruction.IsFinal);
        Assert.Contains("Settlement report shows PAY-889", instruction.RecordedTransitions[^1].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void CancelAfterReview_InManualReview_IsCancelledAndFinal()
    {
        PaymentInstruction instruction = InManualReview();

        instruction.CancelAfterReview("Annuitant deceased; claims team to handle", Now, "operator:ops-console");

        Assert.Equal(PaymentInstructionStatus.Cancelled, instruction.Status);
        Assert.True(instruction.IsFinal);
    }

    /// <summary>
    /// A correction: a Pending instruction has not reached the Payment Service, so it can be cancelled, which frees
    /// the annuity for a new instruction with the corrected values.
    /// </summary>
    [Fact]
    public void Cancel_Pending_IsCancelledAndFinal()
    {
        PaymentInstruction instruction = NewInstruction();

        instruction.Cancel("Amount corrected by the annuity team", Now, "operator:ops-console");

        Assert.Equal(PaymentInstructionStatus.Cancelled, instruction.Status);
        Assert.True(instruction.IsFinal);
        Assert.Equal(PaymentInstructionStatus.Cancelled, instruction.RecordedTransitions[^1].To);
    }

    [Fact]
    public void Cancel_InManualReview_IsCancelled()
    {
        PaymentInstruction instruction = InManualReview();

        instruction.Cancel("Amount corrected by the annuity team", Now, Actor);

        Assert.Equal(PaymentInstructionStatus.Cancelled, instruction.Status);
    }

    /// <summary>
    /// A Succeeded instruction is live at the Payment Service, so it can't simply be marked Cancelled: it waits in
    /// CancelRequested, still holding the annuity, until the Payment Service confirms. Reconciliation is due now.
    /// </summary>
    [Fact]
    public void Cancel_Succeeded_AsksThePaymentServiceFirst()
    {
        PaymentInstruction instruction = Succeeded();

        instruction.Cancel("Amount corrected by the annuity team", Now, Actor);

        Assert.Equal(PaymentInstructionStatus.CancelRequested, instruction.Status);
        Assert.False(instruction.IsFinal);
        Assert.Equal(Now, instruction.NextAttemptAtUtc);
        Assert.Equal(0, instruction.ReconciliationAttempts);
        Assert.Equal("PAY-889", instruction.ExternalPaymentId);
    }

    /// <summary>
    /// The cancel ran out of attempts and went to ManualReview, but the payment may still be live at the Payment
    /// Service. Cancelling it here would free the annuity and let the correction pay it a second time, so the
    /// operator's cancel asks the Payment Service again instead.
    /// </summary>
    [Fact]
    public void Cancel_ManualReviewAfterACancelAttempt_AsksThePaymentServiceAgain()
    {
        PaymentInstruction instruction = ManualReviewAfterCancelAttempts();

        instruction.Cancel("Try the cancel again", Now, Actor);

        Assert.Equal(PaymentInstructionStatus.CancelRequested, instruction.Status);
        Assert.Equal(0, instruction.ReconciliationAttempts);
        Assert.Equal(Now, instruction.NextAttemptAtUtc);
    }

    /// <summary>
    /// The review call's Cancel follows the same rule: live at the Payment Service means cancel it there first.
    /// </summary>
    [Fact]
    public void CancelAfterReview_ManualReviewAfterACancelAttempt_AsksThePaymentServiceAgain()
    {
        PaymentInstruction instruction = ManualReviewAfterCancelAttempts();

        instruction.CancelAfterReview("Try the cancel again", Now, Actor);

        Assert.Equal(PaymentInstructionStatus.CancelRequested, instruction.Status);
    }

    /// <summary>
    /// The Payment Service has no live payment under this reference (404, or the payment was rejected there). That
    /// contradicts our Succeeded record, but nothing can be paid by it, so the annuity is freed for the correction.
    /// The code is kept so the contradiction can be looked into.
    /// </summary>
    [Fact]
    public void MarkNotLiveAtPaymentService_CancelRequested_IsCancelledWithTheCode()
    {
        PaymentInstruction instruction = CancelRequested();

        instruction.MarkNotLiveAtPaymentService("PAYMENT_NOT_ACTIVE", Now, Actor);

        Assert.Equal(PaymentInstructionStatus.Cancelled, instruction.Status);
        Assert.Equal("PAYMENT_NOT_ACTIVE", instruction.LastErrorCode);
        Assert.Contains("PAYMENT_NOT_ACTIVE", instruction.RecordedTransitions[^1].Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// The audit column holds 300 characters, and the API allows a 250-character reason: the operator's full reason
    /// must fit with the prefix.
    /// </summary>
    [Fact]
    public void Cancel_Succeeded_KeepsTheOperatorsFullReasonInTheAuditColumn()
    {
        PaymentInstruction instruction = Succeeded();

        instruction.Cancel(new string('x', 250), Now, Actor);

        Assert.True(instruction.RecordedTransitions[^1].Reason.Length <= 300);
    }

    [Fact]
    public void MarkCancelledByPaymentService_CancelRequested_IsCancelledAndFinal()
    {
        PaymentInstruction instruction = CancelRequested();

        instruction.MarkCancelledByPaymentService(Now, Actor);

        Assert.Equal(PaymentInstructionStatus.Cancelled, instruction.Status);
        Assert.True(instruction.IsFinal);
    }

    /// <summary>
    /// The Payment Service refused (for example the payment run has started): the instruction is still live there,
    /// so it goes back to Succeeded, with the refusal recorded.
    /// </summary>
    [Fact]
    public void MarkCancelRefusedByPaymentService_CancelRequested_GoesBackToSucceeded()
    {
        PaymentInstruction instruction = CancelRequested();

        instruction.MarkCancelRefusedByPaymentService("CANCEL_NOT_ALLOWED", Now, Actor);

        Assert.Equal(PaymentInstructionStatus.Succeeded, instruction.Status);
        Assert.Equal("CANCEL_NOT_ALLOWED", instruction.LastErrorCode);
        Assert.Contains("CANCEL_NOT_ALLOWED", instruction.RecordedTransitions[^1].Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// No clear answer to the cancel (timeout, 503): it stays CancelRequested, the attempt is recorded as a status
    /// check, and it's tried again later. A cancel is idempotent, so trying again is safe.
    /// </summary>
    [Fact]
    public void MarkCancelInconclusive_BelowTheLimit_StaysAndSchedulesTheNextTry()
    {
        PaymentInstruction instruction = CancelRequested();
        DateTime next = Now.AddSeconds(20);

        instruction.MarkCancelInconclusive("HTTP_503", Now, next, MaxReconciliationAttempts, Actor);

        Assert.Equal(PaymentInstructionStatus.CancelRequested, instruction.Status);
        Assert.Equal(1, instruction.ReconciliationAttempts);
        Assert.Equal(next, instruction.NextAttemptAtUtc);
        Assert.Equal("HTTP_503", Assert.Single(instruction.RecordedChecks).OutcomeCode);
    }

    [Fact]
    public void MarkCancelInconclusive_AtTheLimit_GoesToManualReview()
    {
        PaymentInstruction instruction = CancelRequested();

        for (int i = 0; i < MaxReconciliationAttempts; i++)
        {
            instruction.MarkCancelInconclusive("TIMEOUT", Now, Now, MaxReconciliationAttempts, Actor);
        }

        Assert.Equal(PaymentInstructionStatus.ManualReview, instruction.Status);
    }

    [Fact]
    public void CancelOutcomes_NotCancelRequested_AreRefused()
    {
        PaymentInstruction instruction = Succeeded();

        Assert.Throws<InvalidStatusTransitionException>(() => instruction.MarkCancelledByPaymentService(Now, Actor));
        Assert.Throws<InvalidStatusTransitionException>(() => instruction.MarkCancelRefusedByPaymentService("X", Now, Actor));
        Assert.Throws<InvalidStatusTransitionException>(() => instruction.MarkCancelInconclusive("X", Now, Now, MaxReconciliationAttempts, Actor));
        Assert.Throws<InvalidStatusTransitionException>(() => instruction.MarkNotLiveAtPaymentService("X", Now, Actor));
    }

    /// <summary>
    /// Submitting and Unknown may already have been paid but we don't know yet: wait until they settle. A cancel
    /// already in progress, and final statuses, can't be cancelled again.
    /// </summary>
    [Fact]
    public void Cancel_InFlightOrFinished_IsRefused()
    {
        PaymentInstruction cancelled = NewInstruction();
        cancelled.Cancel("reason", Now, Actor);
        PaymentInstruction failed = Unknown();
        failed.MarkFailed("ACCOUNT_CLOSED", Now, Actor);

        foreach (PaymentInstruction instruction in new[] { Submitting(), Unknown(), CancelRequested(), cancelled, failed })
        {
            PaymentInstructionStatus before = instruction.Status;
            Assert.Throws<InvalidStatusTransitionException>(() => instruction.Cancel("reason", Now, Actor));
            Assert.Equal(before, instruction.Status);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Cancel_WithoutAReason_IsRefused(string reason)
    {
        PaymentInstruction instruction = NewInstruction();

        Assert.ThrowsAny<ArgumentException>(() => instruction.Cancel(reason, Now, Actor));
        Assert.Equal(PaymentInstructionStatus.Pending, instruction.Status);
    }

    [Fact]
    public void ReviewDecisions_NotInManualReview_AreRefused()
    {
        PaymentInstruction instruction = Unknown();

        Assert.Throws<InvalidStatusTransitionException>(() => instruction.ResendAfterReview("reason", Now, Actor));
        Assert.Throws<InvalidStatusTransitionException>(() => instruction.MarkSucceededAfterReview("PAY-1", "reason", Now, Actor));
        Assert.Throws<InvalidStatusTransitionException>(() => instruction.CancelAfterReview("reason", Now, Actor));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ReviewDecisions_WithoutAReason_AreRefused(string reason)
    {
        PaymentInstruction instruction = InManualReview();

        Assert.ThrowsAny<ArgumentException>(() => instruction.ResendAfterReview(reason, Now, Actor));
        Assert.ThrowsAny<ArgumentException>(() => instruction.CancelAfterReview(reason, Now, Actor));
        Assert.ThrowsAny<ArgumentException>(() => instruction.MarkSucceededAfterReview("PAY-1", reason, Now, Actor));
        Assert.Equal(PaymentInstructionStatus.ManualReview, instruction.Status);
    }

    /// <summary>
    /// The P-12345 story at the entity level: Pending, Submitting, Unknown, Succeeded, each recorded in order with
    /// versions 1 to 4.
    /// </summary>
    [Fact]
    public void Transitions_FullTimeoutScenario_RecordsEveryChangeInOrderWithRisingVersions()
    {
        PaymentInstruction instruction = NewInstruction();
        instruction.ClaimForSubmission(Now, Lease, Actor);
        instruction.MarkOutcomeUnknown("TIMEOUT", Now, Now, Actor);
        instruction.MarkSucceeded("PAY-889", Now, Actor);

        PaymentInstructionStatus[] path = [.. instruction.RecordedTransitions.Select(t => t.To)];
        int[] versions = [.. instruction.RecordedTransitions.Select(t => t.StatusVersion)];

        Assert.Equal(
            [PaymentInstructionStatus.Pending, PaymentInstructionStatus.Submitting, PaymentInstructionStatus.Unknown, PaymentInstructionStatus.Succeeded],
            path);
        Assert.Equal([1, 2, 3, 4], versions);
    }

    /// <summary>
    /// After a save the recorded transitions are cleared, so the next save doesn't write the same audit rows and
    /// events again.
    /// </summary>
    [Fact]
    public void ClearRecordedTransitions_AfterSave_EmptiesTheList()
    {
        PaymentInstruction instruction = NewInstruction();

        instruction.ClearRecordedTransitions();

        Assert.Empty(instruction.RecordedTransitions);
    }

    /// <summary>
    /// After review, an instruction that ran out of submission attempts can be sent again straight away; it doesn't
    /// go back to ManualReview immediately.
    /// </summary>
    [Fact]
    public void ResendAfterReview_ReachedReviewBecauseSubmissionsRanOut_ResetsAttemptsAndIsDueNow()
    {
        PaymentInstruction instruction = Unknown();
        instruction.MarkNotReceivedByPaymentService(Now, maxSubmissionAttempts: 1, Actor);

        instruction.ResendAfterReview("Provider was down all morning", Now, "operator");

        Assert.Equal(PaymentInstructionStatus.Pending, instruction.Status);
        Assert.Equal(0, instruction.SubmissionAttempts);
        Assert.Equal(0, instruction.ReconciliationAttempts);
    }

    [Fact]
    public void Statuses_HaveTheValuesStoredInTheLookupTable()
    {
        Assert.Equal(1, (byte)PaymentInstructionStatus.Pending);
        Assert.Equal(2, (byte)PaymentInstructionStatus.Submitting);
        Assert.Equal(3, (byte)PaymentInstructionStatus.Unknown);
        Assert.Equal(4, (byte)PaymentInstructionStatus.Succeeded);
        Assert.Equal(5, (byte)PaymentInstructionStatus.Failed);
        Assert.Equal(6, (byte)PaymentInstructionStatus.ManualReview);
        Assert.Equal(7, (byte)PaymentInstructionStatus.Cancelled);
    }

    /// <summary>
    /// A new Pending P-12345 instruction; tests change the amount, payment day or reference to test one rule.
    /// </summary>
    private static PaymentInstruction NewInstruction(decimal amount = 18500.00m, int paymentDay = 25, string reference = "P-12345") =>
        PaymentInstruction.Create(
            new NewPaymentInstruction
            {
                Id = Guid.NewGuid(),
                Reference = reference,
                SourceEventId = Guid.NewGuid(),
                AnnuityId = "ANN-100245",
                ClientId = "C-78456",
                Amount = amount,
                Frequency = PaymentFrequency.Monthly,
                PaymentDay = paymentDay,
                BankAccountId = "BA-4598",
                TraceParent = null,
            },
            Now,
            Actor);

    /// <summary>
    /// An instruction claimed for submission, with a 30 s lease.
    /// </summary>
    private static PaymentInstruction Submitting()
    {
        PaymentInstruction instruction = NewInstruction();
        instruction.ClaimForSubmission(Now, Lease, Actor);
        return instruction;
    }

    /// <summary>
    /// An instruction whose submission timed out.
    /// </summary>
    private static PaymentInstruction Unknown()
    {
        PaymentInstruction instruction = Submitting();
        instruction.MarkOutcomeUnknown("TIMEOUT", Now, Now, Actor);
        return instruction;
    }

    /// <summary>
    /// An instruction the Payment Service accepted, with payment id PAY-889.
    /// </summary>
    private static PaymentInstruction Succeeded()
    {
        PaymentInstruction instruction = Unknown();
        instruction.MarkSucceeded("PAY-889", Now, Actor);
        return instruction;
    }

    /// <summary>
    /// A Succeeded instruction an operator asked to cancel, waiting for the Payment Service to confirm.
    /// </summary>
    private static PaymentInstruction CancelRequested()
    {
        PaymentInstruction instruction = Succeeded();
        instruction.Cancel("Amount corrected", Now, Actor);
        return instruction;
    }

    /// <summary>
    /// A Succeeded instruction whose cancel got no clear answer until the attempts ran out: ManualReview, and the
    /// payment may still be live at the Payment Service.
    /// </summary>
    private static PaymentInstruction ManualReviewAfterCancelAttempts()
    {
        PaymentInstruction instruction = CancelRequested();
        for (int attempt = 0; attempt < MaxReconciliationAttempts; attempt++)
        {
            instruction.MarkCancelInconclusive("HTTP_503", Now, Now, MaxReconciliationAttempts, Actor);
        }

        return instruction;
    }

    /// <summary>
    /// An instruction that reached ManualReview after the maximum number of inconclusive status checks.
    /// </summary>
    private static PaymentInstruction InManualReview()
    {
        PaymentInstruction instruction = Unknown();
        for (int check = 0; check < MaxReconciliationAttempts; check++)
        {
            instruction.MarkReconciliationInconclusive("HTTP_503", Now, Now, MaxReconciliationAttempts, Actor);
        }

        return instruction;
    }
}
