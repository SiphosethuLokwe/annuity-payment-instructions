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

public sealed class SubmitDueInstructionsHandlerTests
{
    private readonly FakeInboxRepository _inbox = new();
    private readonly FakePaymentInstructionRepository _instructions = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakePaymentServiceClient _paymentService = new();
    private readonly FakeMetrics _metrics = new();
    private readonly FakeTimeProvider _time = new(TestData.Now);

    public SubmitDueInstructionsHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_instructions, _inbox);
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

    [Fact]
    public async Task SubmitDueAsync_ClaimFails_DiscardsCountsAndRethrows()
    {
        Pending();
        _unitOfWork.FailSaveNumber = 1;

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => Handler().SubmitPendingInstructionsAsync(CancellationToken.None));

        Assert.Empty(_paymentService.Submissions);
        Assert.Equal(1, _metrics.Count($"worker_failure:{WorkerNames.InstructionSubmitter}"));
    }

    private PaymentInstruction Pending(string reference = "P-12345", string annuityId = "ANN-100245")
    {
        PaymentInstruction instruction = TestData.Instruction(reference, annuityId);
        _instructions.Instructions.Add(instruction);
        return instruction;
    }

    private SubmitDueInstructionsHandler Handler(int maxSubmissionAttempts = 5) =>
        new(
            _instructions,
            _unitOfWork,
            _paymentService,
            TestData.Backoff(),
            TestData.Processing(maxSubmissionAttempts: maxSubmissionAttempts),
            _time,
            _metrics,
            NullLogger<SubmitDueInstructionsHandler>.Instance);
}
