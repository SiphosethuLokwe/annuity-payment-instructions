using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities;

/// <summary>
/// An activation that could not become an instruction (malformed, invalid, not eligible, already active).
/// It leaves the InboxMessage table as soon as it is rejected, so the inbox only holds work in progress,
/// and is kept here with the original payload and the reason. Its EventId and Kafka position still block
/// a redelivery of the same message.
/// </summary>
public sealed class RejectedInboxMessage
{
    public const int DetailMaxLength = 500;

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

    /// <summary>Only through <see cref="InboxMessage.Reject"/>, which checks the message is still Received.</summary>
    internal static RejectedInboxMessage Create(InboxMessage message, InboxRejectionReason reason, string detail, string? annuityId, DateTime nowUtc) =>
        new()
        {
            Id = message.Id,
            EventId = message.EventId,
            Topic = message.Topic,
            Partition = message.Partition,
            Offset = message.Offset,
            Payload = message.Payload,
            AnnuityId = annuityId,
            Reason = reason,
            Detail = detail.Length > DetailMaxLength ? detail[..DetailMaxLength] : detail,
            ProcessingAttempts = message.ProcessingAttempts,
            ReceivedAtUtc = message.ReceivedAtUtc,
            RejectedAtUtc = nowUtc,
        };
}
