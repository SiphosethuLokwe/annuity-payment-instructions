using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Helpers;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Service.Tracing;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Domain.UnitOfWork;

namespace PaymentInstructions.Application.Service.Handlers;

/// <summary>
/// Resolves Unknown instructions (and Submitting ones whose lease expired after a crash) by asking the
/// Payment Service what happened. Also carries out cancels an operator asked for on Succeeded instructions
/// (CancelRequested), by asking the Payment Service to cancel and acting on its answer. It never resends: "never received" returns the instruction to Pending,
/// and the submission worker resends it with the same reference.
/// </summary>
/// <remarks>
/// Job 4, run every second by <c>InstructionReconcilerWorker</c>. This is what makes a timeout (the P-12345 case)
/// safe: we find out what really happened before doing anything else.
/// </remarks>
public sealed class ReconcileInstructionsHandler(
    IPaymentInstructionRepository instructions,
    IPaymentInstructionsUnitOfWork unitOfWork,
    IPaymentServiceClient paymentService,
    RetryBackoff backoff,
    IOptions<ProcessingOptions> options,
    TimeProvider timeProvider,
    IPaymentInstructionMetrics metrics,
    ILogger<ReconcileInstructionsHandler> logger)
{
    private const string Actor = WorkerNames.InstructionReconciler;

    private readonly ProcessingOptions _options = options.Value;

    /// <summary>
    /// One run: claims due Unknown instructions (and stuck Submitting ones), then checks each with the Payment Service.
    /// Returns how many were checked.
    /// </summary>
    public async Task<int> ReconcileUnknownInstructionsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<PaymentInstruction> claimed = await ClaimUnknownInstructionsAsync(cancellationToken);
        if (claimed.Count == 0)
        {
            return 0;
        }

        int reconciled = 0;
        foreach (PaymentInstruction instruction in claimed)
        {
            using Activity? activity = InstructionTracing.Start(InstructionTracing.ReconcileOperation, instruction.TraceParent);
            activity?.SetTag(InstructionTracing.ReferenceTag, instruction.Reference);
            try
            {
                if (instruction.Status == PaymentInstructionStatus.CancelRequested)
                {
                    await CancelWithPaymentServiceAsync(instruction, cancellationToken);
                }
                else
                {
                    await CheckStatusWithPaymentServiceAsync(instruction, cancellationToken);
                }


                reconciled++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                unitOfWork.DiscardChanges();
                metrics.RecordReconciliation(MetricOutcomes.Error);
                logger.LogError(ex, "Could not reconcile {InstructionReference}; it stays {Status} and is tried again", instruction.Reference, instruction.Status);
            }
        }

        return reconciled;
    }

    /// <summary>
    /// In one short transaction: lock due rows (Unknown and due, or Submitting with an expired lease), turn the stuck
    /// Submitting ones into Unknown, push every row's next attempt 30 s ahead (<c>Defer</c>), save, commit.
    /// </summary>
    /// <remarks>
    /// Saving here changes each row's RowVersion. That is what stops a paused submit worker: its lease renewal save
    /// now fails and it doesn't send.
    /// </remarks>
    private async Task<IReadOnlyList<PaymentInstruction>> ClaimUnknownInstructionsAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(
                async ct =>
                {
                    DateTime nowUtc = timeProvider.GetUtcNow().UtcDateTime;
                    IReadOnlyList<PaymentInstruction> due = await instructions.LockDueForReconciliationAsync(_options.BatchSize, nowUtc, ct);
                    foreach (PaymentInstruction instruction in due)
                    {
                        if (instruction.IsLeaseExpired(nowUtc))
                        {
                            instruction.MarkLeaseExpired(nowUtc, Actor);
                            metrics.RecordReconciliation(MetricOutcomes.LeaseExpired);
                            logger.LogWarning("Instruction {InstructionReference} was left Submitting with an expired lease; treating its outcome as Unknown", instruction.Reference);
                        }

                        instruction.Defer(nowUtc + _options.ClaimDuration);
                    }

                    await unitOfWork.SaveChangesAsync(ct);
                    return due;
                },
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            unitOfWork.DiscardChanges();
            metrics.RecordWorkerFailure(Actor);
            logger.LogError(ex, "Could not claim instructions for reconciliation");
            throw;
        }
    }

    /// <summary>
    /// GETs the payment by reference and acts on the answer: paid = Succeeded, refused = Failed, 404 (never received)
    /// = Pending to resend with the same reference, no clear answer = stay Unknown and check again later.
    /// </summary>
    /// <remarks>
    /// "Paid" without a payment id is treated as no clear answer: we only mark Succeeded with proof. After 10 checks
    /// with no clear answer the instruction goes to ManualReview, logged as an error.
    /// </remarks>
    private async Task CheckStatusWithPaymentServiceAsync(PaymentInstruction instruction, CancellationToken cancellationToken)
    {
        StatusLookup lookup = await paymentService.GetStatusAsync(instruction.Reference, cancellationToken);
        DateTime nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        switch (lookup.Kind)
        {
            case StatusLookupKind.Succeeded when !string.IsNullOrWhiteSpace(lookup.ExternalPaymentId):
                instruction.MarkSucceeded(lookup.ExternalPaymentId, nowUtc, Actor);
                metrics.RecordReconciliation(MetricOutcomes.Succeeded);
                break;
            case StatusLookupKind.Succeeded:
                logger.LogWarning("Payment Service reported {InstructionReference} paid without a payment id; it stays Unknown", instruction.Reference);
                instruction.MarkReconciliationInconclusive(PaymentInstruction.MissingPaymentIdErrorCode, nowUtc, nowUtc + backoff.DelayFor(instruction.ReconciliationAttempts + 1), _options.MaxReconciliationAttempts, Actor);
                metrics.RecordReconciliation(MetricOutcomes.Inconclusive);
                break;
            case StatusLookupKind.Failed:
                instruction.MarkFailed(lookup.Code, nowUtc, Actor);
                metrics.RecordReconciliation(MetricOutcomes.Failed);
                break;
            case StatusLookupKind.NotFound:
                instruction.MarkNotReceivedByPaymentService(nowUtc, _options.MaxSubmissionAttempts, Actor);
                metrics.RecordReconciliation(MetricOutcomes.NotReceived);
                break;
            case StatusLookupKind.Inconclusive:
                instruction.MarkReconciliationInconclusive(lookup.Code, nowUtc, nowUtc + backoff.DelayFor(instruction.ReconciliationAttempts + 1), _options.MaxReconciliationAttempts, Actor);
                metrics.RecordReconciliation(MetricOutcomes.Inconclusive);
                break;
            default:
                throw new InvalidOperationException($"Unhandled status lookup {lookup.Kind}.");
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (instruction.Status == PaymentInstructionStatus.ManualReview)
        {
            metrics.RecordManualReview(MetricOutcomes.StageReconciliation);
            logger.LogError("Instruction {InstructionReference} moved to ManualReview ({LookupCode})", instruction.Reference, lookup.Code);
            return;
        }

        logger.LogInformation("Reconciled {InstructionReference}: Payment Service says {LookupKind}; now {Status}", instruction.Reference, lookup.Kind, instruction.Status);
    }

    /// <summary>
    /// Asks the Payment Service to cancel a CancelRequested instruction and acts on the answer: confirmed = Cancelled
    /// (the annuity is free for the correction), refused = back to Succeeded (still live there), not live there = Cancelled
    /// (a contradiction, logged as an error), no clear answer = stay CancelRequested and send the cancel again later.
    /// </summary>
    /// <remarks>
    /// Unlike a payment, sending the cancel again is safe: cancelling twice leaves it cancelled. After the attempt limit
    /// (<c>Processing:MaxReconciliationAttempts</c>) the instruction goes to ManualReview, logged as an error.
    /// </remarks>
    private async Task CancelWithPaymentServiceAsync(PaymentInstruction instruction, CancellationToken cancellationToken)
    {
        CancelOutcome outcome = await paymentService.CancelAsync(instruction.Reference, cancellationToken);
        DateTime nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        switch (outcome.Kind)
        {
            case CancelOutcomeKind.Cancelled:
                instruction.MarkCancelledByPaymentService(nowUtc, Actor);
                metrics.RecordReconciliation(MetricOutcomes.CancelConfirmed);
                break;
            case CancelOutcomeKind.Refused:
                instruction.MarkCancelRefusedByPaymentService(outcome.Code, nowUtc, Actor);
                metrics.RecordReconciliation(MetricOutcomes.CancelRefused);
                break;
            case CancelOutcomeKind.NotLive:
                // Contradicts our Succeeded record, but nothing can be paid by it: free the annuity, flag it loudly.
                instruction.MarkNotLiveAtPaymentService(outcome.Code, nowUtc, Actor);
                logger.LogError("Cancel of {InstructionReference}: the Payment Service has no live payment ({CancelCode}), contradicting our Succeeded record; cancelled", instruction.Reference, outcome.Code);
                metrics.RecordReconciliation(MetricOutcomes.CancelNotLive);
                break;
            case CancelOutcomeKind.Inconclusive:
                instruction.MarkCancelInconclusive(outcome.Code, nowUtc, nowUtc + backoff.DelayFor(instruction.ReconciliationAttempts + 1), _options.MaxReconciliationAttempts, Actor);
                metrics.RecordReconciliation(MetricOutcomes.Inconclusive);
                break;
            default:
                throw new InvalidOperationException($"Unhandled cancel outcome {outcome.Kind}.");
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (instruction.Status == PaymentInstructionStatus.ManualReview)
        {
            metrics.RecordManualReview(MetricOutcomes.StageReconciliation);
            logger.LogError("Cancel of {InstructionReference} moved to ManualReview ({CancelCode})", instruction.Reference, outcome.Code);
            return;
        }

        logger.LogInformation("Cancel of {InstructionReference}: Payment Service says {CancelKind}; now {Status}", instruction.Reference, outcome.Kind, instruction.Status);
    }
}
