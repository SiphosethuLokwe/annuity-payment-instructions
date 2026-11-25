namespace PaymentInstructions.Application.Abstractions;

public sealed record PaymentSubmission
{
    public required string Reference { get; init; }

    public required string AnnuityId { get; init; }

    public required decimal Amount { get; init; }

    public required string Currency { get; init; }

    public required string Frequency { get; init; }

    public required int PaymentDay { get; init; }

    public required string BankAccountId { get; init; }
}
