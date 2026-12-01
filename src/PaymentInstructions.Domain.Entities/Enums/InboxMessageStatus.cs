namespace PaymentInstructions.Domain.Entities.Enums;

/// <summary>
/// Where an incoming activation message is in the inbox.
/// Values are stored as TINYINT and seeded into the InboxMessageStatus lookup table. Never renumber, and never
/// reuse 3: it was Rejected, which is no longer an inbox state (rejected messages move to RejectedInboxMessage).
/// </summary>
public enum InboxMessageStatus : byte
{
    /// <summary>Saved from Kafka and waiting for the inbox job (<c>CreateInstructionFromInboxHandler</c>) to process it.</summary>
    Received = 1,

    /// <summary>A payment instruction was created from it. Kept 30 days to catch late duplicates, then archived.</summary>
    Processed = 2,

    /// <summary>
    /// Gave up after too many temporary failures (the annuity system stayed unavailable). No longer picked up;
    /// a person has to look at it.
    /// </summary>
    Failed = 4,
}
