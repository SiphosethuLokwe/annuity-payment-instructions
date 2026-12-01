using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities;

/// <summary>
/// Everything needed to create a payment instruction, passed to <see cref="PaymentInstruction.Create"/>.
/// </summary>
/// <remarks>
/// Built by <c>CreateInstructionFromInboxHandler</c> from a validated activation event. A record instead of a
/// long list of method parameters, so the fields are named at the call site and can't be swapped by mistake.
/// </remarks>
public sealed record NewPaymentInstruction
{
    public required Guid Id { get; init; }

    /// <summary>Our own reference (P-10001...), from a SQL sequence. Sent as the Idempotency-Key.</summary>
    public required string Reference { get; init; }

    /// <summary>The eventId of the activation it came from. Unique, so one event can only create one instruction.</summary>
    public required Guid SourceEventId { get; init; }

    public required string AnnuityId { get; init; }

    public required string ClientId { get; init; }

    public required decimal Amount { get; init; }

    public required PaymentFrequency Frequency { get; init; }

    public required int PaymentDay { get; init; }

    public required string BankAccountId { get; init; }

    /// <summary>W3C trace context every later step of this instruction is traced under.</summary>
    public required string? TraceParent { get; init; }
}
