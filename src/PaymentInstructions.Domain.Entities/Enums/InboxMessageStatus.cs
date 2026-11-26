namespace PaymentInstructions.Domain.Entities.Enums;

/// <summary>Values are stored as TINYINT and seeded into the InboxMessageStatus lookup table. Never renumber.</summary>
public enum InboxMessageStatus : byte
{
    Received = 1,
    Processed = 2,
    Rejected = 3,
    Failed = 4,
}
