namespace PaymentInstructions.Domain.Entities.Enums;

/// <summary>
/// Why an activation message could not become a payment instruction. Stored on <see cref="RejectedInboxMessage"/>
/// and sent in the rejection event. Set by <c>CreateInstructionFromInboxHandler</c>, checked in this order.
/// </summary>
/// <remarks>Each one is a verdict on the message itself, so a retry would give the same answer and none is retried.</remarks>
public enum InboxRejectionReason
{
    /// <summary>Not valid JSON for an activation, or it has no eventId.</summary>
    MalformedPayload = 1,

    /// <summary>The <c>schemaVersion</c> is one this service doesn't understand.</summary>
    UnsupportedSchemaVersion = 2,

    /// <summary>Valid JSON, but a field breaks a rule (for example an amount of zero, or payment day 31). Checked by the validator.</summary>
    InvalidPayload = 3,

    /// <summary>The annuity system doesn't know this annuity id.</summary>
    AnnuityNotFound = 4,

    /// <summary>The annuity system knows it but says it may not be paid (for example it is suspended).</summary>
    NotEligible = 5,

    /// <summary>The annuity already has a live (not Failed or Cancelled) instruction; only one is allowed at a time.</summary>
    ActiveInstructionExists = 6,
}
