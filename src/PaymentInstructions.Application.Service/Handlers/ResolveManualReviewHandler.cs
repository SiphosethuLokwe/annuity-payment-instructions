using Microsoft.Extensions.Logging;
using PaymentInstructions.Application.Service.Models;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Exceptions;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.UnitOfWork;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;

namespace PaymentInstructions.Application.Service.Handlers;

/// <summary>
/// Applies an operator's decision to an instruction in ManualReview, through the state machine, so the change
/// gets its audit row (with the operator as actor and their reason) and its status event like any other.
/// RowVersion makes a decision on a row another process changed meanwhile fail instead of overwriting it.
/// </summary>
/// <remarks>
/// Called by the review endpoint (<c>POST .../review</c> in <c>ManualReviewEndpoints</c>), which has already checked
/// the request and the caller's scope.
/// </remarks>
public sealed class ResolveManualReviewHandler(
    IUnitOfWorkFactory<IPaymentInstructionsUnitOfWork> unitOfWorkFactory,
    TimeProvider timeProvider,
    IPaymentInstructionMetrics metrics,
    ILogger<ResolveManualReviewHandler> logger)
{
    /// <summary>
    /// Loads the instruction, applies the decision and saves. The result tells the endpoint which HTTP answer to give
    /// (200, 404, or 409 for "not in ManualReview" and "changed meanwhile").
    /// </summary>
    public async Task<ManualReviewResult> ResolveAsync(ResolveManualReviewCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        using IPaymentInstructionsUnitOfWork unitOfWork = unitOfWorkFactory.Create();
        string decision = MetricDecision(command.Decision);
        logger.LogInformation("Operator {Actor} decided {Decision} for instruction {InstructionId}", command.Actor, command.Decision, command.InstructionId);

        PaymentInstruction? instruction = await unitOfWork.PaymentInstructionRepository.GetAsync(command.InstructionId, cancellationToken);
        if (instruction is null)
        {
            return ManualReviewResult.NotFound;
        }

        try
        {
            Apply(instruction, command, timeProvider.GetUtcNow().UtcDateTime);
        }
        catch (InvalidStatusTransitionException ex)
        {
            metrics.RecordManualReviewDecision(decision, MetricOutcomes.Refused);
            logger.LogWarning(ex, "Decision {Decision} refused: {InstructionReference} is {Status}, not ManualReview", command.Decision, instruction.Reference, instruction.Status);
            return ManualReviewResult.NotInManualReview;
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException ex)
        {
            unitOfWork.DiscardChanges();
            metrics.RecordManualReviewDecision(decision, MetricOutcomes.Conflict);
            logger.LogWarning(ex, "Decision {Decision} for {InstructionReference} not saved: the row changed meanwhile", command.Decision, instruction.Reference);
            return ManualReviewResult.ChangedByAnotherProcess;
        }

        metrics.RecordManualReviewDecision(decision, MetricOutcomes.Applied);
        logger.LogInformation("Instruction {InstructionReference} is now {Status} after manual review by {Actor}", instruction.Reference, instruction.Status, command.Actor);
        return ManualReviewResult.Resolved;
    }

    /// <summary>
    /// Calls the matching state-machine method. Each one throws <c>InvalidStatusTransitionException</c> if the
    /// instruction isn't in ManualReview, which <see cref="ResolveAsync"/> turns into a refusal.
    /// </summary>
    private static void Apply(PaymentInstruction instruction, ResolveManualReviewCommand command, DateTime nowUtc)
    {
        switch (command.Decision)
        {
            case ReviewDecision.Resend:
                instruction.ResendAfterReview(command.Reason, nowUtc, command.Actor);
                break;
            case ReviewDecision.MarkSucceeded:
                instruction.MarkSucceededAfterReview(command.ExternalPaymentId!, command.Reason, nowUtc, command.Actor);
                break;
            case ReviewDecision.Cancel:
                instruction.CancelAfterReview(command.Reason, nowUtc, command.Actor);
                break;
            default:
                throw new InvalidOperationException($"Unhandled review decision {command.Decision}.");
        }
    }

    /// <summary>The decision as a metric label (resend, mark_succeeded, cancel).</summary>
    private static string MetricDecision(ReviewDecision decision) => decision switch
    {
        ReviewDecision.Resend => MetricOutcomes.DecisionResend,
        ReviewDecision.MarkSucceeded => MetricOutcomes.DecisionMarkSucceeded,
        ReviewDecision.Cancel => MetricOutcomes.DecisionCancel,
        _ => throw new InvalidOperationException($"Unhandled review decision {decision}."),
    };
}
