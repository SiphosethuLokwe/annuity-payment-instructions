using PaymentInstructions.Domain.Inbox;

namespace PaymentInstructions.Infrastructure.Persistence.Entities;

internal sealed class InboxMessageStatusLookup
{
    public required InboxMessageStatus Id { get; init; }

    public required string Name { get; init; }
}
