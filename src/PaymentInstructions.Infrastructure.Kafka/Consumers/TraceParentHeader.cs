using System.Diagnostics;
using System.Text;
using Confluent.Kafka;
using PaymentInstructions.Infrastructure.Kafka.Constants;

namespace PaymentInstructions.Infrastructure.Kafka.Consumers;

/// <summary>Reads the W3C traceparent header. A missing or malformed value is dropped, never stored.</summary>
/// <remarks>
/// Used by <c>ActivationConsumerWorker</c>. The value is saved on the inbox row and the instruction, so the later
/// jobs (create, submit, reconcile) join the publisher's trace and one activation shows as one trace in Jaeger.
/// </remarks>
internal static class TraceParentHeader
{
    /// <summary>Returns the last <c>traceparent</c> header value if it is valid, otherwise null.</summary>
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
