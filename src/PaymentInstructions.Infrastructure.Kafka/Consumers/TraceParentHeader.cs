using System.Diagnostics;
using System.Text;
using Confluent.Kafka;
using PaymentInstructions.Infrastructure.Kafka.Constants;

namespace PaymentInstructions.Infrastructure.Kafka.Consumers;

/// <summary>Reads the W3C traceparent header. A missing or malformed value is dropped, never stored.</summary>
internal static class TraceParentHeader
{
    public static string? Read(Headers? headers)
    {
        if (headers is null || !headers.TryGetLastBytes(KafkaHeaders.TraceParent, out byte[] bytes) || bytes is null)
        {
            return null;
        }

        string value = Encoding.UTF8.GetString(bytes);
        return ActivityContext.TryParse(value, null, out _) ? value : null;
    }
}
