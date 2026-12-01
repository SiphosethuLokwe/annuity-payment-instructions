using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities.Lookups;

/// <summary>
/// One row of the <c>InboxMessageStatus</c> lookup table: a status number and its name. The table is seeded from
/// <see cref="InboxMessageStatus"/> by the migrations.
/// </summary>
/// <remarks>
/// It exists so <c>InboxMessage.StatusId</c> has a foreign key (the database refuses an unknown status number)
/// and so someone reading the tables in SQL can join to see "Received" instead of 1. Code never loads it.
/// </remarks>
public sealed class InboxMessageStatusLookup
{
    public required InboxMessageStatus Id { get; init; }

    public required string Name { get; init; }
}
