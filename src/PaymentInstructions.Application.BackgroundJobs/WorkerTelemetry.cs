using System.Diagnostics;

namespace PaymentInstructions.Application.BackgroundJobs;

/// <summary>
/// The OpenTelemetry source for the background jobs' spans (one span per run, started in <see cref="PollingWorker"/>).
/// The host's tracing setup subscribes to <see cref="ActivitySourceName"/>; without that, the spans are dropped.
/// </summary>
public static class WorkerTelemetry
{
    public const string ActivitySourceName = "PaymentInstructions.Workers";

    public static ActivitySource Source { get; } = new(ActivitySourceName);
}
