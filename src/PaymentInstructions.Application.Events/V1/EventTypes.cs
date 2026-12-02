namespace PaymentInstructions.Application.Events.V1;

/// <summary>
/// The <c>eventType</c> values on the events we read and write, and the schema version we support.
/// Constants, so a typo can't silently create a new event type.
/// </summary>
public static class EventTypes
{
    public const string AnnuityActivated = "AnnuityActivated";
    public const string PaymentInstructionStatusChanged = "PaymentInstructionStatusChanged";
    public const string PaymentInstructionRejected = "PaymentInstructionRejected";
    /// <summary>
    /// The version we read and write. An activation with any other schemaVersion is rejected as
    /// UnsupportedSchemaVersion rather than guessed at.
    /// </summary>
    public const int SchemaVersion = 1;
}
