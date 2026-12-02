using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities;

/// <summary>
/// An activation that could not become an instruction (malformed, invalid, not eligible, already active).
/// It leaves the InboxMessage table as soon as it is rejected, so the inbox only holds work in progress,
/// and is kept here with the original payload and the reason. Its EventId and Kafka position still block
/// a redelivery of the same message.
/// </summary>
/// <remarks>
/// Created by <see cref="InboxMessage.Reject"/>; moved into its table by <c>IInboxRepository.MoveToRejected</c>.
/// Archived after its retention period by the archive job.
/// </remarks>
public sealed class RejectedInboxMessage
{
    /// <summary>The longest <see cref="Detail"/> kept; longer text is cut so it fits the column.</summary>
    public const int DetailMaxLength = 500;

    /// <summary>Used only by EF Core when it loads a row. Code must go through <see cref="InboxMessage.Reject"/>.</summary>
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

    /// <summary>The annuity id from the payload, if it could be read and was a sensible length; otherwise null.</summary>
    public string? AnnuityId { get; private set; }

    /// <summary>The category of rejection.</summary>
    public InboxRejectionReason Reason { get; private set; }

    /// <summary>The details in words, for example which fields failed validation.</summary>
    public string Detail { get; private set; } = default!;

    public int ProcessingAttempts { get; private set; }

    public DateTime ReceivedAtUtc { get; private set; }

    public DateTime RejectedAtUtc { get; private set; }

    /// <summary>
    /// Copies the inbox message (same id, payload and Kafka position) and adds the reason. Only through
    /// <see cref="InboxMessage.Reject"/>, which checks the message is still Received. <c>internal</c> so nothing
    /// else can create one.
    /// </summary>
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
