namespace PaymentInstructions.Domain.Models.Queries;

public sealed record StatusCount
{
    public required string Status { get; init; }

    public required int Count { get; init; }
}
