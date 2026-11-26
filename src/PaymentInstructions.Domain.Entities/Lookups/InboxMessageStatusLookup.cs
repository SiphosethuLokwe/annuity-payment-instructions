using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities.Lookups;

public sealed class InboxMessageStatusLookup
{
    public required InboxMessageStatus Id { get; init; }

    public required string Name { get; init; }
}
