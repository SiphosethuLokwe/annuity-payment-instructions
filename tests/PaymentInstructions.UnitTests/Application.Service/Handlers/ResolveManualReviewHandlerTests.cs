using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Application.Service.Models;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Application.Service.Handlers;

public sealed class ResolveManualReviewHandlerTests
{
    private const string Operator = "operator:operations-console";

    private readonly FakeInboxRepository _inbox = new();
    private readonly FakePaymentInstructionRepository _instructions = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMetrics _metrics = new();
    private readonly FakeTimeProvider _time = new(TestData.Now);

    public ResolveManualReviewHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_instructions, _inbox);
    }

    [Fact]
    public async Task ResolveAsync_Resend_ReturnsItToPendingAndAuditsTheOperator()
    {
        PaymentInstruction instruction = InManualReview();

        ManualReviewResult result = await Handler().ResolveAsync(Command(instruction, ReviewDecision.Resend), CancellationToken.None);

        Assert.Equal(ManualReviewResult.Resolved, result);
        Assert.Equal(PaymentInstructionStatus.Pending, instruction.Status);
        StatusTransition saved = _unitOfWork.SavedTransitions[^1].Transition;
        Assert.Equal(Operator, saved.Actor);
        Assert.Equal(1, _metrics.Count($"review:{MetricOutcomes.DecisionResend}:{MetricOutcomes.Applied}"));
    }

    [Fact]
    public async Task ResolveAsync_MarkSucceeded_StoresThePaymentId()
    {
        PaymentInstruction instruction = InManualReview();

        await Handler().ResolveAsync(Command(instruction, ReviewDecision.MarkSucceeded, "PAY-889"), CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Succeeded, instruction.Status);
        Assert.Equal("PAY-889", instruction.ExternalPaymentId);
    }

    [Fact]
    public async Task ResolveAsync_Cancel_CancelsIt()
    {
        PaymentInstruction instruction = InManualReview();

        await Handler().ResolveAsync(Command(instruction, ReviewDecision.Cancel), CancellationToken.None);

        Assert.Equal(PaymentInstructionStatus.Cancelled, instruction.Status);
    }

    [Fact]
    public async Task ResolveAsync_UnknownInstruction_IsNotFound()
    {
        ResolveManualReviewCommand command = Command(TestData.Instruction(), ReviewDecision.Resend);

        Assert.Equal(ManualReviewResult.NotFound, await Handler().ResolveAsync(command, CancellationToken.None));
    }

    [Fact]
    public async Task ResolveAsync_NotInManualReview_IsRefusedAndNothingIsSaved()
    {
        PaymentInstruction instruction = TestData.Instruction();
        _instructions.Instructions.Add(instruction);

        ManualReviewResult result = await Handler().ResolveAsync(Command(instruction, ReviewDecision.Resend), CancellationToken.None);

        Assert.Equal(ManualReviewResult.NotInManualReview, result);
        Assert.Equal(PaymentInstructionStatus.Pending, instruction.Status);
        Assert.Equal(0, _unitOfWork.SaveCount);
        Assert.Equal(1, _metrics.Count($"review:{MetricOutcomes.DecisionResend}:{MetricOutcomes.Refused}"));
    }

    [Fact]
    public async Task ResolveAsync_RowChangedWhileDeciding_ReportsTheConflict()
    {
        PaymentInstruction instruction = InManualReview();
        _unitOfWork.FailNextSaveWith = new ConcurrencyConflictException("row version changed");

        ManualReviewResult result = await Handler().ResolveAsync(Command(instruction, ReviewDecision.Cancel), CancellationToken.None);

        Assert.Equal(ManualReviewResult.ChangedByAnotherProcess, result);
        Assert.Equal(1, _unitOfWork.DiscardCount);
        Assert.Equal(1, _metrics.Count($"review:{MetricOutcomes.DecisionCancel}:{MetricOutcomes.Conflict}"));
    }

    private PaymentInstruction InManualReview()
    {
        PaymentInstruction instruction = TestData.Instruction();
        instruction.ClaimForSubmission(TestData.Now, TimeSpan.FromSeconds(30), "test");
        instruction.MarkSubmissionTransientFailure("HTTP_503", TestData.Now, TestData.Now, maxSubmissionAttempts: 1, "test");
        instruction.ClearRecordedTransitions();
        _instructions.Instructions.Add(instruction);
        return instruction;
    }

    private static ResolveManualReviewCommand Command(PaymentInstruction instruction, ReviewDecision decision, string? externalPaymentId = null) => new()
    {
        InstructionId = instruction.Id,
        Decision = decision,
        Reason = "Checked with the provider",
        ExternalPaymentId = externalPaymentId,
        Actor = Operator,
    };

    private ResolveManualReviewHandler Handler() =>
        new(_instructions, _unitOfWork, _time, _metrics, NullLogger<ResolveManualReviewHandler>.Instance);
}
