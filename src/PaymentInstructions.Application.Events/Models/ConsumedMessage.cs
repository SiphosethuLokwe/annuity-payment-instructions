namespace PaymentInstructions.Application.Events.Models;

/// <summary>
/// One Kafka message as the consumer read it, handed to <c>AnnuityActivatedHandler</c>. Topic, partition and offset
/// together identify the message exactly, so a redelivery of the same message is recognised even without an eventId.
/// </summary>
public sealed record ConsumedMessage
{
    public required string Topic { get; init; }

    public required int Partition { get; init; }

    public required long Offset { get; init; }

    /// <summary>The raw message body, kept exactly as received (not yet checked).</summary>
    public required string Payload { get; init; }

    /// <summary>The W3C traceparent header, when the publisher sent a valid one.</summary>
    public required string? TraceParent { get; init; }
}
