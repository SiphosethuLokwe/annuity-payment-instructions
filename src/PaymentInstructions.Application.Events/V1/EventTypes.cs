namespace PaymentInstructions.Application.Events.V1;

public static class EventTypes
{
    public const string AnnuityActivated = "AnnuityActivated";
    public const string PaymentInstructionStatusChanged = "PaymentInstructionStatusChanged";
    public const string PaymentInstructionRejected = "PaymentInstructionRejected";
    public const int SchemaVersion = 1;
}
