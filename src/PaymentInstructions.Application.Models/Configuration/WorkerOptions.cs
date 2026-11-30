namespace PaymentInstructions.Application.Models.Configuration;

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

    public TimeSpan StatusGaugeInterval { get; init; } = TimeSpan.FromSeconds(15);

    public TimeSpan ArchiveCheckInterval { get; init; } = TimeSpan.FromMinutes(1);

    public TimeSpan ConsumerRetryDelay { get; init; } = TimeSpan.FromSeconds(5);

    public bool IsSelected(string workerName) =>
        Only.Length == 0 || Only.Contains(workerName, StringComparer.OrdinalIgnoreCase);
}
