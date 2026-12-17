using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Application.Service.Handlers;

/// <summary>
/// Unit tests for <c>SubmitDueInstructionsHandler</c>, the job that sends Pending instructions to the Payment
/// Service.
/// </summary>
/// <remarks>
/// Each outcome is checked: accepted, so Succeeded; rejected, so Failed; temporary failure, so back to Pending with
/// backoff (ManualReview at the limit); timeout or unclear, so Unknown and <b>not</b> resent. Also covers the lease
/// being renewed before each call and what happens when a save fails.
/// </remarks>
public sealed class SubmitDueInstructionsHandlerTests
{
    private readonly FakeInboxRepository _inbox = new();
    private readonly FakePaymentInstructionRepository _instructions = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakePaymentClient _paymentService = new();
    private readonly FakeMetrics _metrics = new();
    private readonly FakeTimeProvider _time = new(TestData.Now);

    /// <summary>
    /// Wires a fake unit of work to the fake repositories.
    /// </summary>
    public SubmitDueInstructionsHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_instructions, _inbox);
    }

    /// <summary>
    /// Each run creates its own unit of work from the factory and disposes it (TFG pattern), so its DbContext never
    /// outlives the run.
    /// </summary>
    [Fact]
    public async Task SubmitDueAsync_EveryRun_CreatesAndDisposesOneUnitOfWork()
    {
        Pending();
        _paymentService.SubmitOutcomes.Enqueue(new SubmissionOutcome { Kind = SubmissionOutcomeKind.Accepted, ExternalPaymentId = "PAY-889", Code = "OK" });

        await Handler().SubmitPendingInstructionsAsync(CancellationToken.None);

        Assert.Equal(1, _unitOfWork.CreateCount);
        Assert.Equal(1, _unitOfWork.DisposeCount);
    }

    [Fact]
    public async Task SubmitDueAsync_Accepted_SendsTheReferenceAndMarksSucceeded()
    {
        PaymentInstruction instruction = Pending();
        _paymentService.SubmitOutcomes.Enqueue(new SubmissionOutcome { Kind = SubmissionOutcomeKind.Accepted, ExternalPaymentId = "PAY-889", Code = "OK" });

        int submitted = await Handler().SubmitPendingInstructionsAsync(CancellationToken.None);

        Assert.Equal(1, submitted);
        PaymentSubmission sent = Assert.Single(_paymentService.Submissions);
        Assert.Equal("P-12345", sent.Reference);
        Assert.Equal("MONTHLY", sent.Frequency);
        Assert.Equal("ZAR", sent.Currency);
        Assert.Equal(PaymentInstructionStatus.Succeeded, instruction.Status);
        Assert.Equal("PAY-889", instruction.ExternalPaymentId);
        Assert.Equal(
            [PaymentInstructionStatus.Pending, PaymentInstructionStatus.Submitting, PaymentInstructionStatus.Succeeded],
            _unitOfWork.SavedTransitions.Select(t => t.Transition.To));
        Assert.Equal(1, _metrics.Count($"submission:{MetricOutcomes.Succeeded}"));
    }

    /// <summary>
    /// An "accepted" response without a payment id isn't trusted as proof of payment; it goes to Unknown so
    /// reconciliation confirms it.
    /// </summary>
    [Fact]
    public async Task SubmitDueAsync_AcceptedWithoutAPaymentId_MarksUnknownInsteadOfSucceeded()
    {
        PaymentInstruction instruction = Pending();
        _paymentService.SubmitOutcomes.Enqueue(new SubmissionOutcome { Kind = SubmissionOutcomeKind.Accepted, Code = "OK" });

        await Handler().SubmitPendingInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Unknown, instruction.Status);
        Assert.Null(instruction.ExternalPaymentId);
        Assert.Equal(PaymentInstruction.MissingPaymentIdErrorCode, instruction.LastErrorCode);
        Assert.Equal(1, _metrics.Count($"submission:{MetricOutcomes.Unknown}"));
    }

    /// <summary>
    /// Each call takes 20 s here, so by the third instruction the batch's original lease would have run out. Proves
    /// the lease is renewed just before each call: every instruction has the full 30 s when it is sent.
    /// </summary>
    [Fact]
    public async Task SubmitDueAsync_SlowServiceAcrossABatch_EveryInstructionStillHoldsALiveLeaseWhenSent()
    {
        PaymentInstruction[] batch = [Pending("P-1", "ANN-1"), Pending("P-2", "ANN-2"), Pending("P-3", "ANN-3")];
        List<TimeSpan> leaseLeftAtSend = [];
        _paymentService.OnSubmit = submission =>
        {
            PaymentInstruction sending = batch.Single(i => i.Reference == submission.Reference);
            leaseLeftAtSend.Add(sending.LeaseExpiresAtUtc!.Value - _time.GetUtcNow().UtcDateTime);
            _time.Advance(TimeSpan.FromSeconds(20));
        };
        foreach (PaymentInstruction _ in batch)
        {
            _paymentService.SubmitOutcomes.Enqueue(new SubmissionOutcome { Kind = SubmissionOutcomeKind.Unknown, Code = "TIMEOUT" });
        }

        await Handler().SubmitPendingInstructionsAsync(CancellationToken.None);

        Assert.Equal(3, leaseLeftAtSend.Count);
        Assert.All(leaseLeftAtSend, left => Assert.Equal(TimeSpan.FromSeconds(30), left));
    }

    /// <summary>
    /// If the lease-renewal save fails (reconciliation took the row while it waited), that instruction is <b>not</b>
    /// sent, <c>lease_lost</c> is counted, and the batch carries on with the next one.
    /// </summary>
    [Fact]
    public async Task SubmitDueAsync_ReconcilerTookTheInstructionFirst_DoesNotSendItAndCarriesOn()
    {
        Pending("P-1", "ANN-1");
        Pending("P-2", "ANN-2");
        _unitOfWork.FailSaveNumber = 2;
        _paymentService.SubmitOutcomes.Enqueue(new SubmissionOutcome { Kind = SubmissionOutcomeKind.Accepted, ExternalPaymentId = "PAY-2", Code = "OK" });

        int submitted = await Handler().SubmitPendingInstructionsAsync(CancellationToken.None);

        Assert.Equal(1, submitted);
        Assert.Equal(["P-2"], _paymentService.Submissions.Select(s => s.Reference));
        Assert.Equal(1, _metrics.Count($"submission:{MetricOutcomes.LeaseLost}"));
    }

    [Fact]
    public async Task SubmitDueAsync_Rejected_MarksFailedWithoutRetry()
    {
        PaymentInstruction instruction = Pending();
        _paymentService.SubmitOutcomes.Enqueue(new SubmissionOutcome { Kind = SubmissionOutcomeKind.Rejected, Code = "INVALID_BANK_ACCOUNT" });

        await Handler().SubmitPendingInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Failed, instruction.Status);
        Assert.Equal("INVALID_BANK_ACCOUNT", instruction.LastErrorCode);
        Assert.Single(_paymentService.Submissions);
    }

    [Fact]
    public async Task SubmitDueAsync_TransientFailure_ReturnsToPendingWithBackoff()
    {
        PaymentInstruction instruction = Pending();
        _paymentService.SubmitOutcomes.Enqueue(new SubmissionOutcome { Kind = SubmissionOutcomeKind.TransientFailure, Code = "HTTP_503" });

        await Handler().SubmitPendingInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Pending, instruction.Status);
        Assert.Equal(TestData.Now.AddSeconds(10), instruction.NextAttemptAtUtc);
        Assert.Equal(1, _metrics.Count($"submission:{MetricOutcomes.TransientFailure}"));
    }

    /// <summary>
    /// The P-12345 case at the submit step: a timeout means we don't know if it was paid, so it goes to Unknown and
    /// is never resent blindly.
    /// </summary>
    [Fact]
    public async Task SubmitDueAsync_Timeout_MarksUnknownAndDoesNotResend()
    {
        PaymentInstruction instruction = Pending();
        _paymentService.SubmitOutcomes.Enqueue(new SubmissionOutcome { Kind = SubmissionOutcomeKind.Unknown, Code = "TIMEOUT" });
        SubmitDueInstructionsHandler handler = Handler();

        await handler.SubmitPendingInstructionsAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromHours(1));
        int secondRun = await handler.SubmitPendingInstructionsAsync(CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Unknown, instruction.Status);
        Assert.Equal(0, secondRun);
        Assert.Single(_paymentService.Submissions);
        Assert.Equal(1, _metrics.Count($"submission:{MetricOutcomes.Unknown}"));
    }

    /// <summary>
    /// With the Payment Service always down, retries stop at the limit and a person is asked, so there is no endless
    /// loop.
    /// </summary>
    [Fact]
    public async Task SubmitDueAsync_ServiceAlwaysUnavailable_StopsAfterTheLimitInManualReview()
    {
        PaymentInstruction instruction = Pending();
        SubmitDueInstructionsHandler handler = Handler(maxSubmissionAttempts: 3);

        for (int run = 0; run < 6; run++)
        {
            _paymentService.SubmitOutcomes.Enqueue(new SubmissionOutcome { Kind = SubmissionOutcomeKind.TransientFailure, Code = "HTTP_503" });
            await handler.SubmitPendingInstructionsAsync(CancellationToken.None);
            _time.Advance(TimeSpan.FromHours(1));
        }

        Assert.Equal(PaymentInstructionStatus.ManualReview, instruction.Status);
        Assert.Equal(3, _paymentService.Submissions.Count);
        Assert.Equal(1, _metrics.Count($"manual_review:{MetricOutcomes.StageSubmission}"));
    }

    [Fact]
    public async Task SubmitDueAsync_NotYetDue_IsLeftAlone()
    {
        PaymentInstruction instruction = Pending();
        instruction.ClaimForSubmission(TestData.Now, TimeSpan.FromSeconds(30), "test");
        instruction.MarkSubmissionTransientFailure("HTTP_503", TestData.Now, TestData.Now.AddMinutes(5), 5, "test");

        int submitted = await Handler().SubmitPendingInstructionsAsync(CancellationToken.None);

        Assert.Equal(0, submitted);
        Assert.Empty(_paymentService.Submissions);
    }

    /// <summary>
    /// If the call went out but saving the result fails, the instruction is left Submitting with its lease. When the
    /// lease runs out, reconciliation asks the Payment Service, so the result is recovered without a blind resend.
    /// </summary>
    [Fact]
    public async Task SubmitDueAsync_SaveOfTheOutcomeFails_DiscardsCountsAndLeavesItForReconciliation()
    {
        Pending();
        _paymentService.SubmitOutcomes.Enqueue(new SubmissionOutcome { Kind = SubmissionOutcomeKind.Accepted, ExternalPaymentId = "PAY-1", Code = "OK" });
        _unitOfWork.FailSaveNumber = 3; // 1 claim, 2 lease renewal, 3 outcome

        int submitted = await Handler().SubmitPendingInstructionsAsync(CancellationToken.None);

        Assert.Single(_paymentService.Submissions);
        Assert.Equal(0, submitted);
        Assert.Equal(1, _unitOfWork.DiscardCount);
        Assert.Equal(1, _metrics.Count($"submission:{MetricOutcomes.Error}"));
    }

    /// <summary>
    /// If the claim itself can't be saved, nothing is sent and the worker failure is counted.
    /// </summary>
    [Fact]
    public async Task SubmitDueAsync_ClaimFails_DiscardsCountsAndRethrows()
    {
        Pending();
        _unitOfWork.FailSaveNumber = 1;

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => Handler().SubmitPendingInstructionsAsync(CancellationToken.None));

        Assert.Empty(_paymentService.Submissions);
        Assert.Equal(1, _metrics.Count($"worker_failure:{WorkerNames.InstructionSubmitter}"));
    }

    /// <summary>
    /// Adds a new Pending instruction, due now.
    /// </summary>
    private PaymentInstruction Pending(string reference = "P-12345", string annuityId = "ANN-100245")
    {
        PaymentInstruction instruction = TestData.Instruction(reference, annuityId);
        _instructions.Instructions.Add(instruction);
        return instruction;
    }

    /// <summary>
    /// Builds the handler with the fakes and the given submission attempt limit.
    /// </summary>
    private SubmitDueInstructionsHandler Handler(int maxSubmissionAttempts = 5) =>
        new(
            _unitOfWork,
            _paymentService,
            TestData.Backoff(),
            TestData.Processing(maxSubmissionAttempts: maxSubmissionAttempts),
            _time,
            _metrics,
            NullLogger<SubmitDueInstructionsHandler>.Instance);
}
