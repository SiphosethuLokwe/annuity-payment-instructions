using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Exceptions;

namespace PaymentInstructions.Domain.Entities;

/// <summary>
/// An incoming activation message, saved untouched before Kafka is told it has been consumed.
/// Unique on EventId and on (Topic, Partition, Offset) so a redelivery or a duplicate publish is refused.
/// </summary>
public sealed class InboxMessage
{
    /// <summary>Used only by EF Core when it loads a row. Code must use <see cref="Receive"/>.</summary>
    private InboxMessage()
    {
    }

    public long Id { get; private set; }

    public Guid? EventId { get; private set; }

    public string Topic { get; private set; } = default!;

    public int Partition { get; private set; }

    public long Offset { get; private set; }

    public string Payload { get; private set; } = default!;

    public InboxMessageStatus Status { get; private set; }

    public string? LastErrorCode { get; private set; }

    public int ProcessingAttempts { get; private set; }

    public DateTime NextAttemptAtUtc { get; private set; }

    public DateTime ReceivedAtUtc { get; private set; }

    public DateTime? ProcessedAtUtc { get; private set; }

    public Guid? PaymentInstructionId { get; private set; }

    /// <summary>The W3C trace context the activation arrived with, so the instruction joins the publisher's trace.</summary>
    public string? TraceParent { get; private set; }

    /// <summary>
    /// Wraps a Kafka message, exactly as it arrived, as a new <b>Received</b> inbox row, due straight away.
    /// </summary>
    /// <remarks>
    /// Called by the Kafka consumer (<c>AnnuityActivatedHandler</c>). The row is saved before the Kafka offset is
    /// stored, so a crash means Kafka delivers it again rather than losing it. The payload is not checked here;
    /// the inbox job checks it later.
    /// </remarks>
    public static InboxMessage Receive(Guid? eventId, string topic, int partition, long offset, string payload, DateTime nowUtc, string? traceParent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);
        ArgumentNullException.ThrowIfNull(payload);

        if (partition < 0 || offset < 0)
        {
            throw new DomainRuleException("Partition and offset must not be negative.");
        }

        return new InboxMessage
        {
            EventId = eventId,
            Topic = topic,
            Partition = partition,
            Offset = offset,
            Payload = payload,
            Status = InboxMessageStatus.Received,
            NextAttemptAtUtc = nowUtc,
            ReceivedAtUtc = nowUtc,
            TraceParent = traceParent,
        };
    }

    /// <summary>
    /// Received to <b>Processed</b>: a payment instruction was created from this message. Stores which one in
    /// <see cref="PaymentInstructionId"/>.
    /// </summary>
    /// <remarks>
    /// Called by the inbox job (<c>CreateInstructionFromInboxHandler</c>) in the same save as the new instruction.
    /// Processed rows stay for 30 days, so a late duplicate is still recognised, then the archive job moves them.
    /// </remarks>
    public void MarkProcessed(Guid paymentInstructionId, DateTime nowUtc)
    {
        EnsureReceived();

        Status = InboxMessageStatus.Processed;
        PaymentInstructionId = paymentInstructionId;
        ProcessedAtUtc = nowUtc;
        LastErrorCode = null;
    }

    /// <summary>
    /// Turns this message into a <see cref="RejectedInboxMessage"/> (bad payload, not eligible, duplicate and so on).
    /// A rejection is a verdict on the message itself (it won't change on a retry), so the message leaves the
    /// inbox: the caller moves it to RejectedInboxMessage in the same save, which also writes the rejection event.
    /// </summary>
    public RejectedInboxMessage Reject(InboxRejectionReason reason, string detail, string? annuityId, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(detail);
        EnsureReceived();

        return RejectedInboxMessage.Create(this, reason, detail, annuityId, nowUtc);
    }

    /// <summary>
    /// Stays <b>Received</b> and is tried again at <paramref name="nextAttemptAtUtc"/>: the message couldn't be
    /// processed for a temporary reason (the annuity system was unavailable for the eligibility check).
    /// </summary>
    /// <remarks>
    /// Called by the inbox job. Adds 1 to <see cref="ProcessingAttempts"/>. Once it reaches
    /// <paramref name="maxAttempts"/> the message becomes <b>Failed</b> and is no longer picked up.
    /// </remarks>
    public void RecordTransientFailure(string errorCode, DateTime nowUtc, DateTime nextAttemptAtUtc, int maxAttempts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        EnsureReceived();

        ProcessingAttempts++;
        LastErrorCode = errorCode;

        if (ProcessingAttempts >= maxAttempts)
        {
            Status = InboxMessageStatus.Failed;
            ProcessedAtUtc = nowUtc;
            return;
        }

        NextAttemptAtUtc = nextAttemptAtUtc;
    }

    /// <summary>
    /// Stays <b>Received</b> and is looked at again at <paramref name="nextAttemptAtUtc"/>: it is waiting for
    /// something else to finish (the annuity's old instruction being cancelled at the Payment Service). Not a failed
    /// attempt, so <see cref="ProcessingAttempts"/> is unchanged.
    /// </summary>
    /// <remarks>
    /// Called by the inbox job. The wait is bounded by the cancel itself: it ends Cancelled (the message is
    /// processed), back to Succeeded or in ManualReview (the message is rejected as ActiveInstructionExists).
    /// </remarks>
    public void WaitUntil(string reasonCode, DateTime nextAttemptAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        EnsureReceived();

        LastErrorCode = reasonCode;
        NextAttemptAtUtc = nextAttemptAtUtc;
    }

    /// <summary>
    /// "Don't pick me up again until <paramref name="untilUtc"/>." Pushes <see cref="NextAttemptAtUtc"/> forward
    /// without changing the status, so a claimed message is hidden from other copies of the inbox job.
    /// </summary>
    /// <remarks>
    /// Called by the inbox job when it claims a batch (now + <c>ClaimDuration</c>, 30 s). The claim transaction
    /// commits before the messages are worked on, so this date is what keeps other workers away. If the worker
    /// crashes, the message is due again after 30 s. Processing it then sets the real outcome.
    /// </remarks>
    public void Defer(DateTime untilUtc) => NextAttemptAtUtc = untilUtc;

    /// <summary>
    /// The guard on every change: only a <b>Received</b> message can be processed, rejected or retried.
    /// Throws <see cref="DomainRuleException"/> if it is already Processed or Failed.
    /// </summary>
    private void EnsureReceived()
    {
        if (Status != InboxMessageStatus.Received)
        {
            throw new DomainRuleException($"Inbox message {Id} is already {Status}.");
        }
    }
}
