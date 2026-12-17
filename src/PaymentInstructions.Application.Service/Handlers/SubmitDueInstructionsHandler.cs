using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Helpers;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Service.Mappers;
using PaymentInstructions.Application.Service.Tracing;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Interfaces;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;
using PaymentInstructions.Domain.UnitOfWork;

namespace PaymentInstructions.Application.Service.Handlers;

/// <summary>
/// Claims due Pending instructions (one transaction, Submitting + lease), then sends each one with its
/// reference as the Idempotency-Key and records the outcome. A timeout becomes Unknown: it is never
/// resent here. If the process dies mid-call, the lease expires and reconciliation takes over.
/// The batch is sent one by one, so the lease is renewed and saved just before each call: a slow service
/// can't let a later instruction's lease run out while it waits its turn. If the reconciler has taken the
/// instruction in the meantime, that save fails on RowVersion and the instruction is not sent.
/// </summary>
/// <remarks>
/// Job 3, run every second by <c>InstructionSubmitterWorker</c>. Two kinds of save: the claim (many rows, one short
/// transaction, no HTTP inside it) and then, per instruction, the lease renewal and the outcome.
/// </remarks>
public sealed class SubmitDueInstructionsHandler(
    IUnitOfWorkFactory<IPaymentInstructionsUnitOfWork> unitOfWorkFactory,
    IPaymentClientFactory paymentClientFactory,
    RetryBackoff backoff,
    IOptions<ProcessingOptions> options,
    TimeProvider timeProvider,
    IPaymentInstructionMetrics metrics,
    ILogger<SubmitDueInstructionsHandler> logger)
{
    private const string Actor = WorkerNames.InstructionSubmitter;

    private readonly ProcessingOptions _options = options.Value;

    /// <summary>
    /// One run: claims a batch of due Pending instructions, then sends them one at a time. Returns how many got an
    /// answer recorded (any outcome).
    /// </summary>
    public async Task<int> SubmitPendingInstructionsAsync(CancellationToken cancellationToken)
    {
        using IPaymentInstructionsUnitOfWork unitOfWork = unitOfWorkFactory.Create();
        IPaymentClient paymentClient = paymentClientFactory.Create();

        IReadOnlyList<PaymentInstruction> claimed = await ClaimPendingInstructionsAsync(unitOfWork, cancellationToken);
        if (claimed.Count == 0)
        {
            return 0;
        }

        int submitted = 0;
        foreach (PaymentInstruction instruction in claimed)
        {
            using Activity? activity = InstructionTracing.Start(InstructionTracing.SubmitOperation, instruction.TraceParent);
            activity?.SetTag(InstructionTracing.ReferenceTag, instruction.Reference);
            try
            {
                // Renew and save the lease first. If that fails, reconciliation has taken the row: don't send.
                if (!await TryRenewLeaseAsync(unitOfWork, instruction, cancellationToken))
                {
                    continue;
                }

                await SendToPaymentServiceAsync(unitOfWork, paymentClient, instruction, cancellationToken);
                submitted++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // Usually the outcome save failed. We may have sent it, so don't guess: the row stays Submitting, its
                // lease runs out and reconciliation asks the Payment Service.
                unitOfWork.DiscardChanges();
                metrics.RecordSubmission(MetricOutcomes.Error);
                logger.LogError(ex, "Could not record the submission outcome of {InstructionReference}; its lease will expire and reconciliation will check it", instruction.Reference);
            }
        }

        return submitted;
    }

    /// <summary>
    /// In one short transaction: lock up to <c>BatchSize</c> due Pending rows (UPDLOCK, READPAST, so other copies
    /// skip them), move each to Submitting with a lease, save, commit.
    /// </summary>
    /// <remarks>
    /// The transaction ends before any HTTP call, so no database lock is held while waiting on the Payment Service.
    /// From here on, the Submitting status and the lease are what keep other workers away.
    /// </remarks>
    private async Task<IReadOnlyList<PaymentInstruction>> ClaimPendingInstructionsAsync(IPaymentInstructionsUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(
                async ct =>
                {
                    DateTime nowUtc = timeProvider.GetUtcNow().UtcDateTime;
                    IReadOnlyList<PaymentInstruction> due = await unitOfWork.PaymentInstructionRepository.LockDueForSubmissionAsync(_options.BatchSize, nowUtc, ct);
                    foreach (PaymentInstruction instruction in due)
                    {
                        instruction.ClaimForSubmission(nowUtc, _options.SubmissionLease, Actor);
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
            logger.LogError(ex, "Could not claim instructions for submission");
            throw;
        }
    }

    /// <summary>
    /// Pushes the lease forward and saves it, just before the call. Returns false (don't send) if the save fails on
    /// RowVersion, meaning reconciliation changed the row since we claimed it.
    /// </summary>
    /// <remarks>
    /// This is the fencing check: a worker that was slow or paused can't send an instruction someone else now owns.
    /// Logged as "taken over by reconciliation before it was sent" with metric outcome <c>lease_lost</c>.
    /// </remarks>
    private async Task<bool> TryRenewLeaseAsync(IPaymentInstructionsUnitOfWork unitOfWork, PaymentInstruction instruction, CancellationToken cancellationToken)
    {
        instruction.RenewLease(timeProvider.GetUtcNow().UtcDateTime, _options.SubmissionLease);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (ConcurrencyConflictException ex)
        {
            unitOfWork.DiscardChanges();
            metrics.RecordSubmission(MetricOutcomes.LeaseLost);
            logger.LogWarning(ex, "Instruction {InstructionReference} was taken over by reconciliation before it was sent; not sending it", instruction.Reference);
            return false;
        }
    }

    /// <summary>
    /// POSTs the instruction (reference as Idempotency-Key) and turns the answer into the next status:
    /// accepted = Succeeded, refused = Failed, didn't get through = Pending (retry), don't know = Unknown (check, never resend).
    /// </summary>
    /// <remarks>
    /// <c>PaymentClient</c> decides which HTTP results are which. The outcome, its audit row and its event are
    /// saved together.
    /// </remarks>
    private async Task SendToPaymentServiceAsync(IPaymentInstructionsUnitOfWork unitOfWork, IPaymentClient paymentClient, PaymentInstruction instruction, CancellationToken cancellationToken)
    {
        logger.LogInformation("Submitting {InstructionReference}, attempt {Attempt}", instruction.Reference, instruction.SubmissionAttempts);

        SubmissionOutcome outcome = await paymentClient.SubmitAsync(instruction.ToSubmission(), cancellationToken);
        DateTime nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        switch (outcome.Kind)
        {
            case SubmissionOutcomeKind.Accepted when !string.IsNullOrWhiteSpace(outcome.ExternalPaymentId):
                instruction.MarkSucceeded(outcome.ExternalPaymentId, nowUtc, Actor);
                metrics.RecordSubmission(MetricOutcomes.Succeeded);
                break;
            case SubmissionOutcomeKind.Accepted:
                // A success we cannot tie to a provider payment id cannot be verified later, so it is checked, not trusted.
                logger.LogWarning("Payment Service accepted {InstructionReference} without a payment id; checking its status instead", instruction.Reference);
                instruction.MarkOutcomeUnknown(PaymentInstruction.MissingPaymentIdErrorCode, nowUtc, nowUtc + backoff.DelayFor(instruction.ReconciliationAttempts + 1), Actor);
                metrics.RecordSubmission(MetricOutcomes.Unknown);
                break;
            case SubmissionOutcomeKind.Rejected:
                instruction.MarkFailed(outcome.Code, nowUtc, Actor);
                metrics.RecordSubmission(MetricOutcomes.Rejected);
                break;
            case SubmissionOutcomeKind.TransientFailure:
                instruction.MarkSubmissionTransientFailure(outcome.Code, nowUtc, nowUtc + backoff.DelayFor(instruction.SubmissionAttempts), _options.MaxSubmissionAttempts, Actor);
                metrics.RecordSubmission(MetricOutcomes.TransientFailure);
                break;
            case SubmissionOutcomeKind.Unknown:
                instruction.MarkOutcomeUnknown(outcome.Code, nowUtc, nowUtc + backoff.DelayFor(instruction.ReconciliationAttempts + 1), Actor);
                metrics.RecordSubmission(MetricOutcomes.Unknown);
                break;
            default:
                throw new InvalidOperationException($"Unhandled submission outcome {outcome.Kind}.");
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (instruction.Status == PaymentInstructionStatus.ManualReview)
        {
            metrics.RecordManualReview(MetricOutcomes.StageSubmission);
            logger.LogError("Instruction {InstructionReference} moved to ManualReview after {Attempts} submission attempts ({ErrorCode})", instruction.Reference, instruction.SubmissionAttempts, outcome.Code);
            return;
        }

        logger.LogInformation("Instruction {InstructionReference} is now {Status} ({OutcomeCode})", instruction.Reference, instruction.Status, outcome.Code);
    }
}
