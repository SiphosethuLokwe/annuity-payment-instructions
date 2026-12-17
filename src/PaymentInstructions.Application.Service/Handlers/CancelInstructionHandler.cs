using Microsoft.Extensions.Logging;
using PaymentInstructions.Application.Service.Models;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Exceptions;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.UnitOfWork;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;

namespace PaymentInstructions.Application.Service.Handlers;

/// <summary>
/// Cancels an instruction for an operator, so it can be corrected: amounts and bank details can't be amended, so a
/// correction is cancel, then a new activation with the corrected values. Pending and ManualReview are cancelled at
/// once; Succeeded becomes CancelRequested, and reconciliation gets the Payment Service to cancel it. Goes through the state machine, so the
/// cancel gets its audit row (operator and reason) and its status event like any other change.
/// </summary>
/// <remarks>
/// Called by the cancel endpoint (<c>POST .../cancel</c> in <c>CancelInstructionEndpoints</c>), which has already
/// checked the request and the caller's scope. RowVersion makes a cancel fail if the submit job claimed the row
/// after it was loaded, so a cancel never overwrites a send that has started.
/// </remarks>
public sealed class CancelInstructionHandler(
    IUnitOfWorkFactory<IPaymentInstructionsUnitOfWork> unitOfWorkFactory,
    TimeProvider timeProvider,
    IPaymentInstructionMetrics metrics,
    ILogger<CancelInstructionHandler> logger)
{
    /// <summary>
    /// Loads the instruction, cancels it and saves. The result tells the endpoint which HTTP answer to give
    /// (200, 404, or 409 for "not cancellable" and "changed meanwhile").
    /// </summary>
    public async Task<CancelInstructionResult> CancelAsync(CancelInstructionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        using IPaymentInstructionsUnitOfWork unitOfWork = unitOfWorkFactory.Create();
        logger.LogInformation("Operator {Actor} asked to cancel instruction {InstructionId}", command.Actor, command.InstructionId);

        PaymentInstruction? instruction = await unitOfWork.PaymentInstructionRepository.GetAsync(command.InstructionId, cancellationToken);
        if (instruction is null)
        {
            return CancelInstructionResult.NotFound;
        }

        try
        {
            instruction.Cancel(command.Reason, timeProvider.GetUtcNow().UtcDateTime, command.Actor);
        }
        catch (InvalidStatusTransitionException ex)
        {
            metrics.RecordCancellation(MetricOutcomes.Refused);
            logger.LogWarning(ex, "Cancel refused: {InstructionReference} is {Status}", instruction.Reference, instruction.Status);
            return CancelInstructionResult.NotCancellable;
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException ex)
        {
            unitOfWork.DiscardChanges();
            metrics.RecordCancellation(MetricOutcomes.Conflict);
            logger.LogWarning(ex, "Cancel of {InstructionReference} not saved: the row changed meanwhile", instruction.Reference);
            return CancelInstructionResult.ChangedByAnotherProcess;
        }

        if (instruction.Status == PaymentInstructionStatus.CancelRequested)
        {
            metrics.RecordCancellation(MetricOutcomes.CancelRequested);
            logger.LogInformation("Cancel of {InstructionReference} requested by {Actor}; reconciliation will ask the Payment Service", instruction.Reference, command.Actor);
            return CancelInstructionResult.CancelRequested;
        }

        metrics.RecordCancellation(MetricOutcomes.Applied);
        logger.LogInformation("Instruction {InstructionReference} cancelled by {Actor}", instruction.Reference, command.Actor);
        return CancelInstructionResult.Cancelled;
    }
}
