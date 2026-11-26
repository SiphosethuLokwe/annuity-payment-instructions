using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Exceptions;

namespace PaymentInstructions.Domain.Entities;

/// <summary>
/// An incoming activation message, saved untouched before Kafka is told it has been consumed.
/// Unique on EventId and on (Topic, Partition, Offset) so a redelivery or a duplicate publish is refused.
/// </summary>
public sealed class InboxMessage
{
    public const int RejectionDetailMaxLength = 500;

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

    public InboxRejectionReason? RejectionReason { get; private set; }

    public string? RejectionDetail { get; private set; }

    public string? LastErrorCode { get; private set; }

    public int ProcessingAttempts { get; private set; }

    public DateTime NextAttemptAtUtc { get; private set; }

    public DateTime ReceivedAtUtc { get; private set; }

    public DateTime? ProcessedAtUtc { get; private set; }

    public Guid? PaymentInstructionId { get; private set; }

    public InboxRejection? RecordedRejection { get; private set; }

    public static InboxMessage Receive(Guid? eventId, string topic, int partition, long offset, string payload, DateTime nowUtc)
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
        };
    }

    public void MarkProcessed(Guid paymentInstructionId, DateTime nowUtc)
    {
        EnsureReceived();

        Status = InboxMessageStatus.Processed;
        PaymentInstructionId = paymentInstructionId;
        ProcessedAtUtc = nowUtc;
        LastErrorCode = null;
    }

    public void Reject(InboxRejectionReason reason, string detail, string? annuityId, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(detail);
        EnsureReceived();

        string boundedDetail = detail.Length > RejectionDetailMaxLength ? detail[..RejectionDetailMaxLength] : detail;

        Status = InboxMessageStatus.Rejected;
        RejectionReason = reason;
        RejectionDetail = boundedDetail;
        ProcessedAtUtc = nowUtc;
        RecordedRejection = new InboxRejection
        {
            SourceEventId = EventId,
            AnnuityId = annuityId,
            Reason = reason,
            Detail = boundedDetail,
            OccurredAtUtc = nowUtc,
        };
    }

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

    /// <summary>Keeps a claimed row away from other creators while it is being processed.</summary>
    public void Defer(DateTime untilUtc) => NextAttemptAtUtc = untilUtc;

    public void ClearRecordedRejection() => RecordedRejection = null;

    private void EnsureReceived()
    {
        if (Status != InboxMessageStatus.Received)
        {
            throw new DomainRuleException($"Inbox message {Id} is already {Status}.");
        }
    }
}
