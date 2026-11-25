namespace PaymentInstructions.Domain.PaymentInstructions;

/// <summary>Values are stored as TINYINT and seeded into the PaymentInstructionStatus lookup table. Never renumber.</summary>
public enum PaymentInstructionStatus : byte
{
    Pending = 1,
    Submitting = 2,
    Unknown = 3,
    Succeeded = 4,
    Failed = 5,
    ManualReview = 6,
    Cancelled = 7,
}
