namespace PaymentInstructions.Domain.Entities.Enums;

public enum InboxRejectionReason
{
    MalformedPayload = 1,
    UnsupportedSchemaVersion = 2,
    InvalidPayload = 3,
    AnnuityNotFound = 4,
    NotEligible = 5,
    ActiveInstructionExists = 6,
}
