namespace PaymentInstructions.Infrastructure.Kafka.Constants;

public static class KafkaHeaders
{
    public const string EventId = "eventId";
    public const string EventType = "eventType";

    /// <summary>W3C Trace Context header name.</summary>
    public const string TraceParent = "traceparent";
}
