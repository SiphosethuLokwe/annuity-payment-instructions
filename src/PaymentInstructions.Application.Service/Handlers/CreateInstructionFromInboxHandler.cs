using System.Diagnostics;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Constants;
using PaymentInstructions.Application.Events.V1;
using PaymentInstructions.Application.Events.V1.Consumed;
using PaymentInstructions.Application.Helpers;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Service.Tracing;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Interfaces.Exceptions;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Domain.UnitOfWork;

namespace PaymentInstructions.Application.Service.Handlers;

/// <summary>Turns Received inbox messages into Pending instructions, or rejects them with a reason.</summary>
public sealed class CreateInstructionFromInboxHandler(
    IInboxRepository inbox,
    IPaymentInstructionRepository instructions,
    IPaymentInstructionsUnitOfWork unitOfWork,
    IAnnuityEligibilityService eligibility,
    IReferenceGenerator references,
    IValidator<AnnuityActivatedV1> validator,
    RetryBackoff backoff,
    IOptions<ProcessingOptions> options,
    TimeProvider timeProvider,
    IPaymentInstructionMetrics metrics,
    ILogger<CreateInstructionFromInboxHandler> logger)
{
    private const string EligibilityUnavailableCode = "ELIGIBILITY_UNAVAILABLE";
    private const int RejectionAnnuityIdMaxLength = 50;

    private readonly ProcessingOptions _options = options.Value;

    public async Task<int> CreateInstructionsFromInboxAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<long> claimed = await ClaimReceivedMessagesAsync(cancellationToken);
        if (claimed.Count == 0)
        {
            return 0;
        }

        logger.LogDebug("Instruction creator claimed {Count} inbox messages", claimed.Count);

        int processed = 0;
        foreach (long inboxMessageId in claimed)
        {
            try
            {
                if (await ValidateAndCreateInstructionAsync(inboxMessageId, cancellationToken))
                {
                    processed++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                unitOfWork.DiscardChanges();
                metrics.RecordInboxProcessed(MetricOutcomes.Error);
                logger.LogError(ex, "Could not process inbox message {InboxMessageId}; it stays Received and is retried", inboxMessageId);
            }
        }

        return processed;
    }

    /// <summary>
    /// Same pattern as the submission and reconciliation claims: inside one transaction, lock due rows with
    /// UPDLOCK, READPAST (another creator skips them), push their next attempt forward, and save.
    /// </summary>
    private async Task<IReadOnlyList<long>> ClaimReceivedMessagesAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync<IReadOnlyList<long>>(
                async ct =>
                {
                    DateTime nowUtc = timeProvider.GetUtcNow().UtcDateTime;
                    IReadOnlyList<InboxMessage> due = await inbox.LockDueAsync(_options.BatchSize, nowUtc, ct);
                    if (due.Count == 0)
                    {
                        return [];
                    }

                    foreach (InboxMessage message in due)
                    {
                        message.Defer(nowUtc + _options.ClaimDuration);
                    }

                    await unitOfWork.SaveChangesAsync(ct);
                    return [.. due.Select(m => m.Id)];
                },
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            unitOfWork.DiscardChanges();
            metrics.RecordWorkerFailure(WorkerNames.InstructionCreator);
            logger.LogError(ex, "Could not claim inbox messages");
            throw;
        }
    }

    private async Task<bool> ValidateAndCreateInstructionAsync(long inboxMessageId, CancellationToken cancellationToken)
    {
        InboxMessage? message = await inbox.GetAsync(inboxMessageId, cancellationToken);
        if (message is null || message.Status != InboxMessageStatus.Received)
        {
            return false;
        }

        using Activity? activity = InstructionTracing.Start(InstructionTracing.CreateOperation, message.TraceParent);

        if (await inbox.IsAlreadyRejectedAsync(message, cancellationToken))
        {
            await RemoveDuplicateAsync(message, cancellationToken);
            return true;
        }

        DateTime nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        AnnuityActivatedV1? activation = ActivationJson.TryDeserialize(message.Payload);

        if (activation is null || message.EventId is null)
        {
            await RejectInboxMessageAsync(message, InboxRejectionReason.MalformedPayload, "Payload is not a valid AnnuityActivated JSON object with an eventId.", null, nowUtc, cancellationToken);
            return true;
        }

        string? annuityId = BoundedAnnuityId(activation.AnnuityId);

        if (activation.SchemaVersion != EventTypes.SchemaVersion)
        {
            await RejectInboxMessageAsync(message, InboxRejectionReason.UnsupportedSchemaVersion, $"schemaVersion {activation.SchemaVersion} is not supported.", annuityId, nowUtc, cancellationToken);
            return true;
        }

        ValidationResult validation = await validator.ValidateAsync(activation, cancellationToken);
        if (!validation.IsValid)
        {
            string detail = string.Join("; ", validation.Errors.Select(e => $"{e.PropertyName}: {e.ErrorMessage}"));
            await RejectInboxMessageAsync(message, InboxRejectionReason.InvalidPayload, detail, annuityId, nowUtc, cancellationToken);
            return true;
        }

        EligibilityResult eligibilityResult;
        try
        {
            eligibilityResult = await eligibility.CheckAsync(activation.AnnuityId!, cancellationToken);
        }
        catch (EligibilityUnavailableException ex)
        {
            await ScheduleRetryOrFailAsync(message, ex, nowUtc, cancellationToken);
            return true;
        }

        if (eligibilityResult.Outcome == EligibilityOutcome.NotFound)
        {
            await RejectInboxMessageAsync(message, InboxRejectionReason.AnnuityNotFound, "Annuity is not known to the annuity domain.", annuityId, nowUtc, cancellationToken);
            return true;
        }

        if (eligibilityResult.Outcome == EligibilityOutcome.NotEligible)
        {
            await RejectInboxMessageAsync(message, InboxRejectionReason.NotEligible, eligibilityResult.Reason ?? "Annuity is not eligible for payment.", annuityId, nowUtc, cancellationToken);
            return true;
        }

        if (await instructions.HasActiveInstructionAsync(activation.AnnuityId!, cancellationToken))
        {
            await RejectInboxMessageAsync(message, InboxRejectionReason.ActiveInstructionExists, "Annuity already has an active payment instruction.", annuityId, nowUtc, cancellationToken);
            return true;
        }

        await SaveNewInstructionAsync(message, activation, nowUtc, cancellationToken);
        return true;
    }

    private async Task SaveNewInstructionAsync(InboxMessage message, AnnuityActivatedV1 activation, DateTime nowUtc, CancellationToken cancellationToken)
    {
        if (!PaymentFrequencyCodes.TryParse(activation.PaymentFrequency, out PaymentFrequency frequency))
        {
            throw new InvalidOperationException("The validator should have rejected an unknown payment frequency.");
        }

        string reference = await references.NextAsync(cancellationToken);

        PaymentInstruction instruction = PaymentInstruction.Create(
            new NewPaymentInstruction
            {
                Id = Guid.CreateVersion7(timeProvider.GetUtcNow()),
                Reference = reference,
                SourceEventId = message.EventId!.Value,
                AnnuityId = activation.AnnuityId!,
                ClientId = activation.ClientId!,
                Amount = activation.PaymentAmount!.Value,
                Frequency = frequency,
                PaymentDay = activation.PaymentDay!.Value,
                BankAccountId = activation.BankAccountId!,
                TraceParent = Activity.Current?.Id ?? message.TraceParent,
            },
            nowUtc,
            WorkerNames.InstructionCreator);

        await instructions.AddAsync(instruction, cancellationToken);
        message.MarkProcessed(instruction.Id, nowUtc);

        // One transaction: the instruction, its audit row and outbox event, and the inbox row marked Processed.
        await unitOfWork.SaveChangesAsync(cancellationToken);

        metrics.RecordInboxProcessed(MetricOutcomes.Created);
        logger.LogInformation(
            "Created payment instruction {InstructionReference} for annuity {AnnuityId} from event {EventId}",
            instruction.Reference,
            instruction.AnnuityId,
            message.EventId);
    }

    private async Task RejectInboxMessageAsync(
        InboxMessage message,
        InboxRejectionReason reason,
        string detail,
        string? annuityId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        RejectedInboxMessage rejected = message.Reject(reason, detail, annuityId, nowUtc);

        // One save: the row leaves the inbox for RejectedInboxMessage, and the rejection event goes to the outbox.
        inbox.MoveToRejected(message, rejected);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        metrics.RecordInboxProcessed(MetricOutcomes.Rejected);
        logger.LogWarning(
            "Rejected inbox message {InboxMessageId} (event {EventId}, annuity {AnnuityId}): {RejectionReason}",
            message.Id,
            message.EventId,
            annuityId,
            reason);
    }

    private async Task ScheduleRetryOrFailAsync(InboxMessage message, EligibilityUnavailableException ex, DateTime nowUtc, CancellationToken cancellationToken)
    {
        DateTime nextAttemptAtUtc = nowUtc + backoff.DelayFor(message.ProcessingAttempts + 1);
        message.RecordTransientFailure(EligibilityUnavailableCode, nowUtc, nextAttemptAtUtc, _options.MaxEligibilityAttempts);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (message.Status == InboxMessageStatus.Failed)
        {
            metrics.RecordInboxProcessed(MetricOutcomes.Failed);
            logger.LogError(ex, "Eligibility unavailable for inbox message {InboxMessageId} after {Attempts} attempts; marked Failed for a person to resolve", message.Id, message.ProcessingAttempts);
            return;
        }

        metrics.RecordInboxProcessed(MetricOutcomes.Retry);
        logger.LogWarning(ex, "Eligibility unavailable for inbox message {InboxMessageId}; retry {Attempt} at {NextAttemptAtUtc}", message.Id, message.ProcessingAttempts, nextAttemptAtUtc);
    }

    /// <summary>A redelivery that reached the inbox while the original was being rejected; the original already produced the rejection.</summary>
    private async Task RemoveDuplicateAsync(InboxMessage message, CancellationToken cancellationToken)
    {
        inbox.RemoveDuplicate(message);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        metrics.RecordInboxProcessed(MetricOutcomes.Duplicate);
        logger.LogInformation("Removed inbox message {InboxMessageId}: event {EventId} was already rejected", message.Id, message.EventId);
    }

    private static string? BoundedAnnuityId(string? annuityId) =>
        string.IsNullOrWhiteSpace(annuityId) || annuityId.Length > RejectionAnnuityIdMaxLength ? null : annuityId;
}
