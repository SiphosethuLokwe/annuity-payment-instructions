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
/// <remarks>
/// Job 2, run every second by <c>InstructionCreatorWorker</c>. Checks run cheapest first: JSON, schema version,
/// field rules, then the annuity system (eligibility), then "already has a live instruction". A rejection is final;
/// only "annuity system unavailable" is retried.
/// </remarks>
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
    private const string CancelInProgressCode = "CANCEL_IN_PROGRESS";
    private const int RejectionAnnuityIdMaxLength = 50;

    private readonly ProcessingOptions _options = options.Value;

    /// <summary>
    /// One run: claims a batch of due Received messages, then handles them one by one. Returns how many were handled
    /// (created, rejected or rescheduled).
    /// </summary>
    /// <remarks>
    /// Each message gets its own save, so one bad message doesn't undo the others. If one throws, it stays Received
    /// and becomes due again when its 30 s claim runs out.
    /// </remarks>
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
                // Forget this message's unsaved changes so they don't leak into the next message's save.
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
    /// <remarks>
    /// Returns only the ids: each message is loaded again just before it's handled, after the claim transaction has
    /// committed and released its locks. The 30 s <c>Defer</c> is what keeps other copies away from then on.
    /// </remarks>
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

    /// <summary>
    /// Handles one inbox message from start to finish: reject it, schedule a retry, or create the instruction.
    /// Returns false only if the message is gone or no longer Received (another worker finished it).
    /// </summary>
    private async Task<bool> ValidateAndCreateInstructionAsync(long inboxMessageId, CancellationToken cancellationToken)
    {
        InboxMessage? message = await inbox.GetAsync(inboxMessageId, cancellationToken);
        if (message is null || message.Status != InboxMessageStatus.Received)
        {
            return false;
        }

        // Continue the trace the activation arrived with, so this step joins the publisher's trace.
        using Activity? activity = InstructionTracing.Start(InstructionTracing.CreateOperation, message.TraceParent);

        if (await inbox.IsAlreadyRejectedAsync(message, cancellationToken))
        {
            await RemoveDuplicateAsync(message, cancellationToken);
            return true;
        }

        DateTime nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        AnnuityActivatedV1? activation = ActivationJson.TryDeserialize(message.Payload);

        // Cheapest checks first; each failure is a final rejection (it would fail the same way on a retry).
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

        // The only call to another system here. If it's down, that's temporary: retry later, don't reject.
        EligibilityResult eligibilityResult;
        try
        {
            eligibilityResult = await eligibility.CheckAsync(activation.AnnuityId!, cancellationToken);
        }
        catch (EligibilityUnavailableException ex)
        {
            await ScheduleRetryOrFailAsync(message, EligibilityUnavailableCode, ex, nowUtc, cancellationToken);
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

        // One live instruction per annuity. If two messages race past this check, the unique index
        // UX_PaymentInstruction_ActivePerAnnuity refuses the second save; it is retried and then rejected here.
        PaymentInstructionStatus? liveStatus = await instructions.GetActiveInstructionStatusAsync(activation.AnnuityId!, cancellationToken);

        // A correction in progress: the live instruction is being cancelled at the Payment Service. Wait for it
        // rather than reject, and create nothing yet, because the old one may still pay until the cancel is confirmed.
        if (liveStatus == PaymentInstructionStatus.CancelRequested)
        {
            await WaitForCancelAsync(message, nowUtc, cancellationToken);
            return true;
        }

        if (liveStatus is not null)
        {
            await RejectInboxMessageAsync(message, InboxRejectionReason.ActiveInstructionExists, "Annuity already has an active payment instruction.", annuityId, nowUtc, cancellationToken);
            return true;
        }

        await SaveNewInstructionAsync(message, activation, nowUtc, cancellationToken);
        return true;
    }

    /// <summary>
    /// Creates the Pending instruction with a new reference (P-...) from the SQL sequence, and marks the inbox message
    /// Processed, in one save.
    /// </summary>
    /// <remarks>
    /// The id is a GUID v7 (time-ordered), made in code so it is known before the save. A reference taken from the
    /// sequence is never reused, even if this save fails, so there can be gaps; that's fine.
    /// </remarks>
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

    /// <summary>
    /// Final "no" for this message: moves it from the inbox to RejectedInboxMessage and writes a
    /// <c>PaymentInstructionRejected</c> event to the outbox, in one save.
    /// </summary>
    /// <remarks>
    /// The reason goes into the event so the activation side finds out. Logged as a warning, not an error: the system
    /// did the right thing.
    /// </remarks>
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

    /// <summary>
    /// The annuity's instruction is being cancelled for a correction: look again shortly, without using up the
    /// message's attempts. A cancel can take far longer than 5 tries, and the wait ends when the cancel does.
    /// </summary>
    private async Task WaitForCancelAsync(InboxMessage message, DateTime nowUtc, CancellationToken cancellationToken)
    {
        DateTime nextAttemptAtUtc = nowUtc + backoff.DelayFor(1);
        message.WaitUntil(CancelInProgressCode, nextAttemptAtUtc);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        metrics.RecordInboxProcessed(MetricOutcomes.Retry);
        logger.LogInformation("Inbox message {InboxMessageId} waits: the annuity's instruction is being cancelled; next look at {NextAttemptAtUtc}", message.Id, nextAttemptAtUtc);
    }

    /// <summary>
    /// Not now, but not a rejection: the annuity system was unavailable. Keeps the message Received and schedules the next try with backoff. After
    /// <c>Processing:MaxEligibilityAttempts</c> (5) it is marked Failed for a person to look at.
    /// </summary>
    private async Task ScheduleRetryOrFailAsync(InboxMessage message, string errorCode, Exception? ex, DateTime nowUtc, CancellationToken cancellationToken)
    {
        DateTime nextAttemptAtUtc = nowUtc + backoff.DelayFor(message.ProcessingAttempts + 1);
        message.RecordTransientFailure(errorCode, nowUtc, nextAttemptAtUtc, _options.MaxEligibilityAttempts);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (message.Status == InboxMessageStatus.Failed)
        {
            metrics.RecordInboxProcessed(MetricOutcomes.Failed);
            logger.LogError(ex, "Inbox message {InboxMessageId} still blocked ({ErrorCode}) after {Attempts} attempts; marked Failed for a person to resolve", message.Id, errorCode, message.ProcessingAttempts);
            return;
        }

        metrics.RecordInboxProcessed(MetricOutcomes.Retry);
        logger.LogWarning(ex, "Inbox message {InboxMessageId} not processed yet ({ErrorCode}); retry {Attempt} at {NextAttemptAtUtc}", message.Id, errorCode, message.ProcessingAttempts, nextAttemptAtUtc);
    }

    /// <summary>A redelivery that reached the inbox while the original was being rejected; the original already produced the rejection.</summary>
    private async Task RemoveDuplicateAsync(InboxMessage message, CancellationToken cancellationToken)
    {
        inbox.RemoveDuplicate(message);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        metrics.RecordInboxProcessed(MetricOutcomes.Duplicate);
        logger.LogInformation("Removed inbox message {InboxMessageId}: event {EventId} was already rejected", message.Id, message.EventId);
    }

    /// <summary>
    /// The annuity id to put on a rejection, or null if it is missing or too long (over 50 characters) to be a real
    /// one. Stops a garbage value from breaking the save of the rejection itself.
    /// </summary>
    private static string? BoundedAnnuityId(string? annuityId) =>
        string.IsNullOrWhiteSpace(annuityId) || annuityId.Length > RejectionAnnuityIdMaxLength ? null : annuityId;
}
