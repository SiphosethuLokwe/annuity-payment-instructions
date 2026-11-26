namespace PaymentInstructions.Application.Models.Configuration;

public sealed record WorkerOptions
{
    public const string SectionName = "Workers";

    /// <summary>Background workers (creator, submission, reconciliation, outbox, archive, gauges). Off in API tests.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>The Kafka activation consumer.</summary>
    public bool ConsumerEnabled { get; init; } = true;

    public TimeSpan StatusGaugeInterval { get; init; } = TimeSpan.FromSeconds(15);

    public TimeSpan ArchiveCheckInterval { get; init; } = TimeSpan.FromMinutes(1);

    public TimeSpan ConsumerRetryDelay { get; init; } = TimeSpan.FromSeconds(5);
}
