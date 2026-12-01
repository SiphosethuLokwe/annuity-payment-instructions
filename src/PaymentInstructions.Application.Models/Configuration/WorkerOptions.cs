namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>Switches and timings for the background workers (<c>Workers</c> section).</summary>
public sealed record WorkerOptions
{
    public const string SectionName = "Workers";

    /// <summary>Background workers (creator, submission, reconciliation, outbox, archive, gauges). Off in API tests.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>The Kafka activation consumer.</summary>
    public bool ConsumerEnabled { get; init; } = true;

    /// <summary>How often <c>StatusGaugeWorker</c> counts instructions per status for the dashboards.</summary>
    public TimeSpan StatusGaugeInterval { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>How often <c>ArchiveWorker</c> checks whether the nightly archive run is due.</summary>
    public TimeSpan ArchiveCheckInterval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long <c>ActivationConsumerWorker</c> waits before trying to save the same Kafka message again when the
    /// database is down.
    /// </summary>
    public TimeSpan ConsumerRetryDelay { get; init; } = TimeSpan.FromSeconds(5);
}
