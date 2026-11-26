namespace PaymentInstructions.Application.Events.Models;

public sealed record ConsumedMessage
{
    public required string Topic { get; init; }

    public required int Partition { get; init; }

    public required long Offset { get; init; }

    public required string Payload { get; init; }
}
