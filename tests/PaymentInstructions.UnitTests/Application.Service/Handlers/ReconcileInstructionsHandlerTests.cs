using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Application.Service.Handlers;

/// <summary>
/// Unit tests for <c>ReconcileInstructionsHandler</c>, the job that asks the Payment Service what happened to
/// instructions in Unknown (or stuck in Submitting with an expired lease).
/// </summary>
/// <remarks>
/// Answers map to: paid, so Succeeded; failed, so Failed; 404 never received, so back to Pending to resend with the
/// same reference; no clear answer, so stay Unknown and ask again later, and after the limit a person decides
/// (ManualReview). It never resends without asking first.
/// </remarks>
public sealed class ReconcileInstructionsHandlerTests
{
    private readonly FakeInboxRepository _inbox = new();
    private readonly FakePaymentInstructionRepository _instructions = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakePaymentServiceClient _paymentService = new();
    private readonly FakeMetrics _metrics = new();
    private readonly FakeTimeProvider _time = new(TestData.Now);

    /// <summary>
    /// Wires a fake unit of work to the fake repositories.
    /// </summary>
    public ReconcileInstructionsHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_instructions, _inbox);
    }

    /// <summary>
    /// The P-12345 recovery: the status check says paid, so it becomes Succeeded and nothing is sent again.
    /// </summary>
    [Fact]
    public async Task ReconcileDueAsync_PaymentServiceSaysPaid_MarksSucceededWithoutResending()
    {
        PaymentInstruction instruction = Unknown();
        _paymentService.StatusOutcomes.Enqueue(new StatusLookup { Kind = StatusLookupKind.Succeeded, ExternalPaymentId = "PAY-889", Code = "OK" });

        int reconciled = await Handler().ReconcileUnknownInstructionsAsync(CancellationToken.None);

        Assert.Equal(1, reconciled);
        Assert.Equal(["P-12345"], _paymentService.StatusQueries);
        Assert.Empty(_paymentService.Submissions);
        Assert.Equal(PaymentInstructionStatus.Succeeded, instruction.Status);
        Assert.Equal("PAY-889", instruction.ExternalPaymentId);
        Assert.Equal(1, _metrics.Count($"reconciliation:{MetricOutcomes.Succeeded}"));
    }

    /// <summary>
    /// "Paid" without a payment id isn't trusted as proof; it stays Unknown and is checked again.
    /// </summary>
    [Fact]
    public async Task ReconcileDueAsync_PaidWithoutAPaymentId_StaysUnknownAndIsCheckedAgain()
    {
        PaymentInstruction instruction = Unknown();
        _paymentService.StatusOutcomes.Enqueue(new StatusLookup { Kind = StatusLookupKind.Succeeded, Code = "OK" });

        await Handler().ReconcileUnknownInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Unknown, instruction.Status);
        Assert.Null(instruction.ExternalPaymentId);
        Assert.Equal(PaymentInstruction.MissingPaymentIdErrorCode, instruction.LastErrorCode);
        Assert.Equal(1, instruction.ReconciliationAttempts);
        Assert.Equal(1, _metrics.Count($"reconciliation:{MetricOutcomes.Inconclusive}"));
    }

    [Fact]
    public async Task ReconcileDueAsync_PaymentServiceSaysFailed_MarksFailed()
    {
        PaymentInstruction instruction = Unknown();
        _paymentService.StatusOutcomes.Enqueue(new StatusLookup { Kind = StatusLookupKind.Failed, Code = "INVALID_BANK_ACCOUNT" });

        await Handler().ReconcileUnknownInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Failed, instruction.Status);
    }

    /// <summary>
    /// A 404 means the Payment Service never got it, so a resend is safe, with the same reference and therefore the
    /// same idempotency key.
    /// </summary>
    [Fact]
    public async Task ReconcileDueAsync_NeverReceived_ReturnsToPendingForAResendWithTheSameReference()
    {
        PaymentInstruction instruction = Unknown();
        _paymentService.StatusOutcomes.Enqueue(new StatusLookup { Kind = StatusLookupKind.NotFound, Code = "NOT_FOUND" });

        await Handler().ReconcileUnknownInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Pending, instruction.Status);
        Assert.Equal("P-12345", instruction.Reference);
        Assert.Equal(1, _metrics.Count($"reconciliation:{MetricOutcomes.NotReceived}"));
    }

    /// <summary>
    /// No clear answer (for example a 503 on the status check): it stays Unknown and the next check waits longer.
    /// </summary>
    [Fact]
    public async Task ReconcileDueAsync_Inconclusive_StaysUnknownAndBacksOff()
    {
        PaymentInstruction instruction = Unknown();
        _paymentService.StatusOutcomes.Enqueue(new StatusLookup { Kind = StatusLookupKind.Inconclusive, Code = "HTTP_503" });

        await Handler().ReconcileUnknownInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Unknown, instruction.Status);
        Assert.Equal(1, instruction.ReconciliationAttempts);
        Assert.Equal(TestData.Now.AddSeconds(10), instruction.NextAttemptAtUtc);
        (string reference, StatusCheck check) = Assert.Single(_unitOfWork.SavedChecks);
        Assert.Equal("P-12345", reference);
        Assert.Equal("HTTP_503", check.OutcomeCode);
    }

    /// <summary>
    /// After the maximum number of checks, a person decides; the system doesn't guess.
    /// </summary>
    [Fact]
    public async Task ReconcileDueAsync_InconclusivePastTheLimit_GoesToManualReview()
    {
        PaymentInstruction instruction = Unknown();
        ReconcileInstructionsHandler handler = Handler(maxReconciliationAttempts: 3);

        for (int run = 0; run < 5; run++)
        {
            _paymentService.StatusOutcomes.Enqueue(new StatusLookup { Kind = StatusLookupKind.Inconclusive, Code = "HTTP_503" });
            await handler.ReconcileUnknownInstructionsAsync(CancellationToken.None);
            _time.Advance(TimeSpan.FromHours(1));
        }

        Assert.Equal(PaymentInstructionStatus.ManualReview, instruction.Status);
        Assert.Equal(3, _paymentService.StatusQueries.Count);
        Assert.Equal(1, _metrics.Count($"manual_review:{MetricOutcomes.StageReconciliation}"));
    }

    /// <summary>
    /// A worker crashed mid-send (lease expired while Submitting). It may or may not have sent, so it is treated as
    /// Unknown and checked, not resent.
    /// </summary>
    [Fact]
    public async Task ReconcileDueAsync_SubmittingWithExpiredLease_TreatsItAsUnknownAndChecks()
    {
        PaymentInstruction instruction = TestData.Instruction();
        instruction.ClaimForSubmission(TestData.Now, TimeSpan.FromSeconds(30), "test");
        _instructions.Instructions.Add(instruction);
        _time.Advance(TimeSpan.FromMinutes(1));
        _paymentService.StatusOutcomes.Enqueue(new StatusLookup { Kind = StatusLookupKind.Succeeded, ExternalPaymentId = "PAY-1", Code = "OK" });

        await Handler().ReconcileUnknownInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Succeeded, instruction.Status);
        Assert.Contains(_unitOfWork.SavedTransitions, t => t.Transition.To == PaymentInstructionStatus.Unknown);
        Assert.Equal(1, _metrics.Count($"reconciliation:{MetricOutcomes.LeaseExpired}"));
    }

    /// <summary>
    /// A Submitting instruction whose lease is still valid is being worked on right now and must not be touched.
    /// </summary>
    [Fact]
    public async Task ReconcileDueAsync_SubmittingWithLiveLease_IsLeftAlone()
    {
        PaymentInstruction instruction = TestData.Instruction();
        instruction.ClaimForSubmission(TestData.Now, TimeSpan.FromSeconds(30), "test");
        _instructions.Instructions.Add(instruction);

        int reconciled = await Handler().ReconcileUnknownInstructionsAsync(CancellationToken.None);

        Assert.Equal(0, reconciled);
        Assert.Equal(PaymentInstructionStatus.Submitting, instruction.Status);
    }

    /// <summary>
    /// A correction of a Succeeded instruction: reconciliation sends the cancel (never a status GET or a payment),
    /// and on confirmation the instruction is Cancelled, which frees the annuity.
    /// </summary>
    [Fact]
    public async Task ReconcileDueAsync_CancelRequestedAndConfirmed_IsCancelled()
    {
        PaymentInstruction instruction = CancelRequested();
        _paymentService.CancelOutcomes.Enqueue(new CancelOutcome { Kind = CancelOutcomeKind.Cancelled, Code = "OK" });

        int reconciled = await Handler().ReconcileUnknownInstructionsAsync(CancellationToken.None);

        Assert.Equal(1, reconciled);
        Assert.Equal(["P-12345"], _paymentService.CancelRequests);
        Assert.Empty(_paymentService.StatusQueries);
        Assert.Empty(_paymentService.Submissions);
        Assert.Equal(PaymentInstructionStatus.Cancelled, instruction.Status);
        Assert.Equal(1, _metrics.Count($"reconciliation:{MetricOutcomes.CancelConfirmed}"));
    }

    /// <summary>
    /// The Payment Service said no (too late): still live there, so back to Succeeded with the reason.
    /// </summary>
    [Fact]
    public async Task ReconcileDueAsync_CancelRefused_GoesBackToSucceeded()
    {
        PaymentInstruction instruction = CancelRequested();
        _paymentService.CancelOutcomes.Enqueue(new CancelOutcome { Kind = CancelOutcomeKind.Refused, Code = "CANCEL_NOT_ALLOWED" });

        await Handler().ReconcileUnknownInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Succeeded, instruction.Status);
        Assert.Equal("CANCEL_NOT_ALLOWED", instruction.LastErrorCode);
        Assert.Equal(1, _metrics.Count($"reconciliation:{MetricOutcomes.CancelRefused}"));
    }

    /// <summary>
    /// No clear answer: stays CancelRequested and is tried again; after the limit a person decides.
    /// </summary>
    [Fact]
    public async Task ReconcileDueAsync_CancelInconclusive_StaysThenGoesToManualReviewAtTheLimit()
    {
        PaymentInstruction instruction = CancelRequested();
        _paymentService.CancelOutcomes.Enqueue(new CancelOutcome { Kind = CancelOutcomeKind.Inconclusive, Code = "HTTP_503" });

        await Handler(maxReconciliationAttempts: 2).ReconcileUnknownInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.CancelRequested, instruction.Status);
        Assert.Equal(1, _metrics.Count($"reconciliation:{MetricOutcomes.Inconclusive}"));

        _time.SetUtcNow(instruction.NextAttemptAtUtc);
        _paymentService.CancelOutcomes.Enqueue(new CancelOutcome { Kind = CancelOutcomeKind.Inconclusive, Code = "TIMEOUT" });
        await Handler(maxReconciliationAttempts: 2).ReconcileUnknownInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.ManualReview, instruction.Status);
        Assert.Equal(1, _metrics.Count($"manual_review:{MetricOutcomes.StageReconciliation}"));
    }

    /// <summary>
    /// Nothing live at the Payment Service (404, or it holds the payment as rejected): that contradicts our Succeeded
    /// record, but nothing can be paid by it. Cancelled, so the correction can go ahead, with the code kept and a
    /// metric for someone to look into the contradiction.
    /// </summary>
    [Theory]
    [InlineData("NOT_FOUND")]
    [InlineData("PAYMENT_NOT_ACTIVE")]
    public async Task ReconcileDueAsync_CancelNotLive_IsCancelledAndFlagged(string code)
    {
        PaymentInstruction instruction = CancelRequested();
        _paymentService.CancelOutcomes.Enqueue(new CancelOutcome { Kind = CancelOutcomeKind.NotLive, Code = code });

        await Handler().ReconcileUnknownInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Cancelled, instruction.Status);
        Assert.Equal(code, instruction.LastErrorCode);
        Assert.Equal(1, _metrics.Count($"reconciliation:{MetricOutcomes.CancelNotLive}"));
    }

    /// <summary>
    /// Adds a Succeeded instruction an operator asked to cancel (CancelRequested, due now).
    /// </summary>
    private PaymentInstruction CancelRequested()
    {
        PaymentInstruction instruction = TestData.Instruction();
        instruction.ClaimForSubmission(TestData.Now, TimeSpan.FromSeconds(30), "test");
        instruction.MarkSucceeded("PAY-889", TestData.Now, "test");
        instruction.Cancel("Amount corrected", TestData.Now, "operator:operations-console");
        instruction.ClearRecordedTransitions();
        _instructions.Instructions.Add(instruction);
        return instruction;
    }

    /// <summary>
    /// Adds an instruction that timed out on submission (Unknown, check due now).
    /// </summary>
    private PaymentInstruction Unknown()
    {
        PaymentInstruction instruction = TestData.Instruction();
        instruction.ClaimForSubmission(TestData.Now, TimeSpan.FromSeconds(30), "test");
        instruction.MarkOutcomeUnknown("TIMEOUT", TestData.Now, TestData.Now, "test");
        _instructions.Instructions.Add(instruction);
        return instruction;
    }

    /// <summary>
    /// Builds the handler with the fakes and the given check limit.
    /// </summary>
    private ReconcileInstructionsHandler Handler(int maxReconciliationAttempts = 10) =>
        new(
            _instructions,
            _unitOfWork,
            _paymentService,
            TestData.Backoff(),
            TestData.Processing(maxReconciliationAttempts: maxReconciliationAttempts),
            _time,
            _metrics,
            NullLogger<ReconcileInstructionsHandler>.Instance);
}
