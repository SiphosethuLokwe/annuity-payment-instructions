using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities.Lookups;

public sealed class PaymentInstructionStatusLookup
{
    public required PaymentInstructionStatus Id { get; init; }

    public required string Name { get; init; }
}
