using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Application.Service.Handlers;

public sealed class ReconcileInstructionsHandlerTests
{
    private readonly FakeInboxRepository _inbox = new();
    private readonly FakePaymentInstructionRepository _instructions = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakePaymentServiceClient _paymentService = new();
    private readonly FakeMetrics _metrics = new();
    private readonly FakeTimeProvider _time = new(TestData.Now);

    public ReconcileInstructionsHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_instructions, _inbox);
    }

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

    private PaymentInstruction Unknown()
    {
        PaymentInstruction instruction = TestData.Instruction();
        instruction.ClaimForSubmission(TestData.Now, TimeSpan.FromSeconds(30), "test");
        instruction.MarkOutcomeUnknown("TIMEOUT", TestData.Now, TestData.Now, "test");
        _instructions.Instructions.Add(instruction);
        return instruction;
    }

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
