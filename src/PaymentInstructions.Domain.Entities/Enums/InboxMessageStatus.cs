namespace PaymentInstructions.Domain.Entities.Enums;

/// <summary>
/// Values are stored as TINYINT and seeded into the InboxMessageStatus lookup table. Never renumber, and never
/// reuse 3: it was Rejected, which is no longer an inbox state (rejected messages move to RejectedInboxMessage).
/// </summary>
public enum InboxMessageStatus : byte
{
    Received = 1,
    Processed = 2,
    Failed = 4,
}
