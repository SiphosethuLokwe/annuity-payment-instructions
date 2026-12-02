using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>
/// Settings for the nightly archive job (<c>Archive</c> section), which moves old inbox and outbox rows into the
/// <c>archive</c> schema so the working tables stay small.
/// </summary>
/// <remarks>Read by <c>ArchiveWorker</c> (when to run) and <c>ArchiveFinishedMessagesHandler</c> (what to move).</remarks>
public sealed record ArchiveOptions
{
    public const string SectionName = "Archive";

    /// <summary>
    /// How long a processed or rejected inbox row stays in the working table. While it's there, a duplicate of the
    /// same event is recognised and ignored.
    /// </summary>
    public TimeSpan InboxRetention { get; init; } = TimeSpan.FromDays(30);

    /// <summary>How long a published outbox row stays in the working table before it is archived.</summary>
    public TimeSpan OutboxRetention { get; init; } = TimeSpan.FromDays(7);

    /// <summary>The retention of annuities.activated.v1. The inbox must keep rows longer, or a redelivery would slip past.</summary>
    public TimeSpan ActivationTopicRetention { get; init; } = TimeSpan.FromDays(7);

    /// <summary>Below 5,000 so SQL Server does not escalate to a table lock.</summary>
    [Range(1, 4999)]
    public int BatchSize { get; init; } = 4000;

    /// <summary>A cap on batches per night, so one run can't go on for hours after a big backlog.</summary>
    [Range(1, 10000)]
    public int MaxBatchesPerRun { get; init; } = 500;

    /// <summary>Hour of day (UTC) at which the nightly run starts.</summary>
    [Range(0, 23)]
    public int RunAtHourUtc { get; init; } = 2;

    /// <summary>
    /// True if the inbox keeps rows longer than Kafka keeps messages. Checked at startup (the app won't start
    /// otherwise) and again before each archive run.
    /// </summary>
    public bool InboxRetentionIsSafe => InboxRetention > ActivationTopicRetention;
}
