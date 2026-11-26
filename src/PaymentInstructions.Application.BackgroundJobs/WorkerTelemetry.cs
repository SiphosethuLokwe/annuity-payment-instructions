using System.Diagnostics;

namespace PaymentInstructions.Application.BackgroundJobs;

public static class WorkerTelemetry
{
    public const string ActivitySourceName = "PaymentInstructions.Workers";

    public static ActivitySource Source { get; } = new(ActivitySourceName);
}
