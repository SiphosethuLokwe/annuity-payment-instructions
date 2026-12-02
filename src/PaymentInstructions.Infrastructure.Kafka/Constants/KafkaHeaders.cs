namespace PaymentInstructions.Infrastructure.Kafka.Constants;

/// <summary>
/// Names of the Kafka message headers we write and read. Headers let a consumer see what a message is (and trace
/// it) without parsing the JSON body.
/// </summary>
public static class KafkaHeaders
{
    /// <summary>The event's unique id; consumers use it to ignore an event they've already handled.</summary>
    public const string EventId = "eventId";

    /// <summary>What kind of event it is, for example a status change or a rejection.</summary>
    public const string EventType = "eventType";

    /// <summary>W3C Trace Context header name.</summary>
    public const string TraceParent = "traceparent";
}
