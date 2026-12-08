namespace PaymentInstructions.Domain.Entities.Enums;

/// <summary>
/// Where a payment instruction is in its life. The allowed moves between them are enforced by the methods on
/// <see cref="PaymentInstruction"/>. Values are stored as TINYINT and seeded into the PaymentInstructionStatus
/// lookup table. Never renumber.
/// </summary>
public enum PaymentInstructionStatus : byte
{
    /// <summary>Waiting to be sent to the Payment Service, at <c>NextAttemptAtUtc</c>.</summary>
    Pending = 1,

    /// <summary>A worker has claimed it and is sending it now. Protected by a lease (<c>LeaseExpiresAtUtc</c>).</summary>
    Submitting = 2,

    /// <summary>
    /// We sent it but don't know if it was paid (timeout, dropped connection, crash mid-send). Never resent
    /// blindly: reconciliation asks the Payment Service first.
    /// </summary>
    Unknown = 3,

    /// <summary>The Payment Service confirmed the payment. Final.</summary>
    Succeeded = 4,

    /// <summary>The Payment Service clearly refused it. Final; the annuity can get a new instruction.</summary>
    Failed = 5,

    /// <summary>The system gave up retrying or checking, and a person must decide: resend, mark paid or cancel.</summary>
    ManualReview = 6,

    /// <summary>A person decided it will not be paid. Final; the annuity can get a new instruction.</summary>
    Cancelled = 7,

    /// <summary>
    /// It was Succeeded and an operator asked to cancel it (usually to correct it). Reconciliation asks the Payment
    /// Service to cancel; until it confirms, the instruction is still live there, so it still holds the annuity.
    /// </summary>
    CancelRequested = 8,
}
