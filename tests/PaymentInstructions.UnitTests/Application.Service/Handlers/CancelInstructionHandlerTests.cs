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

/// <summary>
/// Unit tests for <c>CancelInstructionHandler</c>: an operator cancels an instruction so it can be corrected.
/// </summary>
/// <remarks>
/// Pending and ManualReview can be cancelled, with the operator and reason audited. Anything that may have reached
/// the Payment Service is refused, and a row changed meanwhile is reported instead of overwritten.
/// </remarks>
public sealed class CancelInstructionHandlerTests
{
    private const string Operator = "operator:operations-console";

    private readonly FakeInboxRepository _inbox = new();
    private readonly FakePaymentInstructionRepository _instructions = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMetrics _metrics = new();
    private readonly FakeTimeProvider _time = new(TestData.Now);

    /// <summary>
    /// Wires a fake unit of work to the fake repositories.
    /// </summary>
    public CancelInstructionHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_instructions, _inbox);
    }

    [Fact]
    public async Task CancelAsync_Pending_CancelsAndAuditsTheOperatorAndReason()
    {
        PaymentInstruction instruction = Added(TestData.Instruction());

        CancelInstructionResult result = await Handler().CancelAsync(Command(instruction), CancellationToken.None);

        Assert.Equal(CancelInstructionResult.Cancelled, result);
        Assert.Equal(PaymentInstructionStatus.Cancelled, instruction.Status);
        StatusTransition saved = _unitOfWork.SavedTransitions[^1].Transition;
        Assert.Equal(Operator, saved.Actor);
        Assert.Contains("Amount corrected", saved.Reason, StringComparison.Ordinal);
        Assert.Equal(1, _metrics.Count($"cancel:{MetricOutcomes.Applied}"));
    }

    /// <summary>
    /// Submitting may be mid-call to the Payment Service; cancelling it could hide a payment. Nothing is saved.
    /// </summary>
    [Fact]
    public async Task CancelAsync_Submitting_IsRefusedAndNothingIsSaved()
    {
        PaymentInstruction instruction = TestData.Instruction();
        instruction.ClaimForSubmission(TestData.Now, TimeSpan.FromSeconds(30), "test");
        Added(instruction);

        CancelInstructionResult result = await Handler().CancelAsync(Command(instruction), CancellationToken.None);

        Assert.Equal(CancelInstructionResult.NotCancellable, result);
        Assert.Equal(PaymentInstructionStatus.Submitting, instruction.Status);
        Assert.Equal(0, _unitOfWork.SaveCount);
        Assert.Equal(1, _metrics.Count($"cancel:{MetricOutcomes.Refused}"));
    }

    /// <summary>
    /// A Succeeded instruction is live at the Payment Service: the cancel is requested, not done, and reconciliation
    /// takes it from here.
    /// </summary>
    [Fact]
    public async Task CancelAsync_Succeeded_RequestsTheCancelFromThePaymentService()
    {
        PaymentInstruction instruction = TestData.Instruction();
        instruction.ClaimForSubmission(TestData.Now, TimeSpan.FromSeconds(30), "test");
        instruction.MarkSucceeded("PAY-889", TestData.Now, "test");
        Added(instruction);

        CancelInstructionResult result = await Handler().CancelAsync(Command(instruction), CancellationToken.None);

        Assert.Equal(CancelInstructionResult.CancelRequested, result);
        Assert.Equal(PaymentInstructionStatus.CancelRequested, instruction.Status);
        Assert.Equal(1, _metrics.Count($"cancel:{MetricOutcomes.CancelRequested}"));
    }

    [Fact]
    public async Task CancelAsync_UnknownInstruction_IsNotFound()
    {
        CancelInstructionCommand command = Command(TestData.Instruction());

        Assert.Equal(CancelInstructionResult.NotFound, await Handler().CancelAsync(command, CancellationToken.None));
    }

    /// <summary>
    /// The submit job claimed the row between the load and the save (row version): the cancel is not applied, so it
    /// can never overwrite a send that has started.
    /// </summary>
    [Fact]
    public async Task CancelAsync_RowChangedMeanwhile_ReportsTheConflict()
    {
        PaymentInstruction instruction = Added(TestData.Instruction());
        _unitOfWork.FailNextSaveWith = new ConcurrencyConflictException("row version changed");

        CancelInstructionResult result = await Handler().CancelAsync(Command(instruction), CancellationToken.None);

        Assert.Equal(CancelInstructionResult.ChangedByAnotherProcess, result);
        Assert.Equal(1, _unitOfWork.DiscardCount);
        Assert.Equal(1, _metrics.Count($"cancel:{MetricOutcomes.Conflict}"));
    }

    /// <summary>
    /// Adds the instruction to the fake repository, with its creation transition already saved.
    /// </summary>
    private PaymentInstruction Added(PaymentInstruction instruction)
    {
        instruction.ClearRecordedTransitions();
        _instructions.Instructions.Add(instruction);
        return instruction;
    }

    /// <summary>
    /// A cancel command for the instruction, made by the test operator.
    /// </summary>
    private static CancelInstructionCommand Command(PaymentInstruction instruction) => new()
    {
        InstructionId = instruction.Id,
        Reason = "Amount corrected by the annuity team",
        Actor = Operator,
    };

    /// <summary>
    /// Builds the handler with the fakes and a fixed clock.
    /// </summary>
    private CancelInstructionHandler Handler() =>
        new(_instructions, _unitOfWork, _time, _metrics, NullLogger<CancelInstructionHandler>.Instance);
}
