using System.Diagnostics;
using PaymentInstructions.Application.Service.Tracing;

namespace PaymentInstructions.UnitTests.Application.Service.Tracing;

public sealed class InstructionTracingTests : IDisposable
{
    private const string TraceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

    private readonly ActivityListener _listener = new()
    {
        ShouldListenTo = source => source.Name == InstructionTracing.ActivitySourceName,
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
    };

    public InstructionTracingTests() => ActivitySource.AddActivityListener(_listener);

    [Fact]
    public void Start_ValidTraceParent_ContinuesThatTrace()
    {
        using Activity? activity = InstructionTracing.Start(InstructionTracing.SubmitOperation, TraceParent);

        Assert.NotNull(activity);
        Assert.Equal("0af7651916cd43dd8448eb211c80319c", activity.TraceId.ToHexString());
        Assert.Equal("b7ad6b7169203331", activity.ParentSpanId.ToHexString());
        Assert.Equal(InstructionTracing.SubmitOperation, activity.OperationName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("garbage")]
    public void Start_NoUsableTraceParent_StartsANewTrace(string? traceParent)
    {
        using Activity? activity = InstructionTracing.Start(InstructionTracing.CreateOperation, traceParent);

        Assert.NotNull(activity);
        Assert.NotEqual("0af7651916cd43dd8448eb211c80319c", activity.TraceId.ToHexString());
    }

    public void Dispose() => _listener.Dispose();
}
