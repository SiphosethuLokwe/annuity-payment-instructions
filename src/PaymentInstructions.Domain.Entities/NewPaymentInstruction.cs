using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities;

public sealed record NewPaymentInstruction
{
    public required Guid Id { get; init; }

    public required string Reference { get; init; }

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
