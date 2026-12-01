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
/// Payment Service what happened. It never resends: "never received" returns the instruction to Pending,
/// and the submission worker resends it with the same reference.
/// </summary>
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
                await CheckStatusWithPaymentServiceAsync(instruction, cancellationToken);
                reconciled++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                unitOfWork.DiscardChanges();
                metrics.RecordReconciliation(MetricOutcomes.Error);
                logger.LogError(ex, "Could not reconcile {InstructionReference}; it stays Unknown and is checked again", instruction.Reference);
            }
        }

        return reconciled;
    }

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
}
