using System.Diagnostics;

namespace PaymentInstructions.Host.Workers;

internal static class WorkerTelemetry
{
    public const string ActivitySourceName = "PaymentInstructions.Workers";

    public static ActivitySource Source { get; } = new(ActivitySourceName);
}
