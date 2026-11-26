using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Exceptions;

namespace PaymentInstructions.Domain.Entities;

/// <summary>
/// An activation that could not become an instruction (malformed, invalid, not eligible, already active).
/// It leaves the InboxMessage table as soon as it is rejected, so the inbox only holds work in progress,
/// and is kept here with the original payload and the reason. Its EventId and Kafka position still block
/// a redelivery of the same message.
/// </summary>
public sealed class RejectedInboxMessage
{
    private RejectedInboxMessage()
    {
    }

    /// <summary>The id the message had in the inbox.</summary>
    public long Id { get; private set; }

    public Guid? EventId { get; private set; }

    public string Topic { get; private set; } = default!;

    public int Partition { get; private set; }

    public long Offset { get; private set; }

    public string Payload { get; private set; } = default!;

    public string? AnnuityId { get; private set; }

    public InboxRejectionReason Reason { get; private set; }

    public string Detail { get; private set; } = default!;

    public int ProcessingAttempts { get; private set; }

    public DateTime ReceivedAtUtc { get; private set; }

    public DateTime RejectedAtUtc { get; private set; }

    public static RejectedInboxMessage From(InboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Status != InboxMessageStatus.Rejected || message.RejectionReason is null || message.ProcessedAtUtc is null)
        {
            throw new DomainRuleException($"Inbox message {message.Id} is {message.Status}; only a rejected message can be moved out of the inbox.");
        }

        return new RejectedInboxMessage
        {
            Id = message.Id,
            EventId = message.EventId,
            Topic = message.Topic,
            Partition = message.Partition,
            Offset = message.Offset,
            Payload = message.Payload,
            AnnuityId = message.RecordedRejection?.AnnuityId,
            Reason = message.RejectionReason.Value,
            Detail = message.RejectionDetail ?? string.Empty,
            ProcessingAttempts = message.ProcessingAttempts,
            ReceivedAtUtc = message.ReceivedAtUtc,
            RejectedAtUtc = message.ProcessedAtUtc.Value,
        };
    }
}
