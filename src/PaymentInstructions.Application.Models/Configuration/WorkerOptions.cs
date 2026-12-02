namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>Switches and timings for the background workers (<c>Workers</c> section).</summary>
public sealed record WorkerOptions
{
    public const string SectionName = "Workers";

    /// <summary>Background workers (creator, submission, reconciliation, outbox, archive, gauges). Off in API tests.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>The Kafka activation consumer.</summary>
    public bool ConsumerEnabled { get; init; } = true;

    /// <summary>
    /// When not empty, only the named workers run (for example <c>instruction-creator</c>), so one job can be
    /// stepped through in a debugger without the others interleaving. Empty, the default, runs them all.
    /// </summary>
    public string[] Only { get; init; } = [];

    /// <summary>How often <c>StatusGaugeWorker</c> counts instructions per status for the dashboards.</summary>
    public TimeSpan StatusGaugeInterval { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>How often <c>ArchiveWorker</c> checks whether the nightly archive run is due.</summary>
    public TimeSpan ArchiveCheckInterval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long <c>ActivationConsumerWorker</c> waits before trying to save the same Kafka message again when the
    /// database is down.
    /// </summary>
    public TimeSpan ConsumerRetryDelay { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// True if this worker should start: <see cref="Only"/> is empty (run everything) or names it (case does not
    /// matter). Called by <c>PollingWorker</c> and <c>ActivationConsumerWorker</c> at startup; a worker that is not
    /// selected logs "disabled by configuration" and does nothing.
    /// </summary>
    public bool IsSelected(string workerName) =>
        Only.Length == 0 || Only.Contains(workerName, StringComparer.OrdinalIgnoreCase);
}
