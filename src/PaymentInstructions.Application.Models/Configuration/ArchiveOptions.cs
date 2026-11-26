using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

public sealed record ArchiveOptions
{
    public const string SectionName = "Archive";

    public TimeSpan InboxRetention { get; init; } = TimeSpan.FromDays(30);

    public TimeSpan OutboxRetention { get; init; } = TimeSpan.FromDays(7);

    /// <summary>The retention of annuities.activated.v1. The inbox must keep rows longer, or a redelivery would slip past.</summary>
    public TimeSpan ActivationTopicRetention { get; init; } = TimeSpan.FromDays(7);

    /// <summary>Below 5,000 so SQL Server does not escalate to a table lock.</summary>
    [Range(1, 4999)]
    public int BatchSize { get; init; } = 4000;

    [Range(1, 10000)]
    public int MaxBatchesPerRun { get; init; } = 500;

    /// <summary>Hour of day (UTC) at which the nightly run starts.</summary>
    [Range(0, 23)]
    public int RunAtHourUtc { get; init; } = 2;

    public bool InboxRetentionIsSafe => InboxRetention > ActivationTopicRetention;
}
