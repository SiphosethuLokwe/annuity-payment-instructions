using System.Diagnostics;

namespace PaymentInstructions.Application.Service.Tracing;

/// <summary>
/// One span per instruction step, parented on the trace context the activation arrived with. Every step of an
/// instruction's life (create, submit, reconcile) therefore shares one trace id, which is also the TraceId on
/// its audit rows and the traceparent on its status events.
/// </summary>
public static class InstructionTracing
{
    public const string ActivitySourceName = "PaymentInstructions.Instructions";
    public const string CreateOperation = "instruction.create";
    public const string SubmitOperation = "instruction.submit";
    public const string ReconcileOperation = "instruction.reconcile";
    public const string ReferenceTag = "payment_instruction.reference";

    private static readonly ActivitySource Source = new(ActivitySourceName);

    /// <summary>
    /// Starts a span for one step of one instruction. If <paramref name="traceParent"/> is a valid W3C traceparent the
    /// span joins that trace; otherwise it starts a new one. Returns null when nothing is listening for traces.
    /// </summary>
    public static Activity? Start(string operation, string? traceParent) =>
        ActivityContext.TryParse(traceParent, null, out ActivityContext parent)
            ? Source.StartActivity(operation, ActivityKind.Internal, parent)
            : Source.StartActivity(operation);
}
