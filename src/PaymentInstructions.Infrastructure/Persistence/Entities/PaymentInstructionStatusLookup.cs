using PaymentInstructions.Domain.PaymentInstructions;

namespace PaymentInstructions.Infrastructure.Persistence.Entities;

internal sealed class PaymentInstructionStatusLookup
{
    public required PaymentInstructionStatus Id { get; init; }

    public required string Name { get; init; }
}
