using System.Text;
using Confluent.Kafka;
using PaymentInstructions.Infrastructure.Kafka.Constants;
using PaymentInstructions.Infrastructure.Kafka.Consumers;

namespace PaymentInstructions.UnitTests.Infrastructure.Kafka.Consumers;

/// <summary>
/// Unit tests for reading the W3C <c>traceparent</c> header from a Kafka message. A missing or malformed header gives
/// null, so a bad header never stops a message from being consumed.
/// </summary>
public sealed class TraceParentHeaderTests
{
    private const string ValidTraceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

    [Fact]
    public void Read_ValidHeader_ReturnsIt()
    {
        Headers headers = new() { { KafkaHeaders.TraceParent, Encoding.UTF8.GetBytes(ValidTraceParent) } };

        Assert.Equal(ValidTraceParent, TraceParentHeader.Read(headers));
    }

    [Theory]
    [InlineData("not-a-trace")]
    [InlineData("00-00000000000000000000000000000000-0000000000000000-01")]
    public void Read_MalformedHeader_ReturnsNull(string value)
    {
        Headers headers = new() { { KafkaHeaders.TraceParent, Encoding.UTF8.GetBytes(value) } };

        Assert.Null(TraceParentHeader.Read(headers));
    }

    [Fact]
    public void Read_NoHeader_ReturnsNull()
    {
        Assert.Null(TraceParentHeader.Read(new Headers()));
        Assert.Null(TraceParentHeader.Read(null));
    }
}
