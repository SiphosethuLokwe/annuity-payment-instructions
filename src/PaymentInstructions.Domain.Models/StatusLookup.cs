namespace PaymentInstructions.Domain.Models;

public sealed record StatusLookup
{
    public required StatusLookupKind Kind { get; init; }

    public string? ExternalPaymentId { get; init; }

    public required string Code { get; init; }
}
