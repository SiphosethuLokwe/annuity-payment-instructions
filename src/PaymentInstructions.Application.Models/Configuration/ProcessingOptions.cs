using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

public sealed record ProcessingOptions
{
    public const string SectionName = "Processing";

    [Range(1, 500)]
    public int BatchSize { get; init; } = 20;

    /// <summary>How long a claimed row is kept away from other workers while it is processed.</summary>
    public TimeSpan ClaimDuration { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Submitting lease, renewed just before each call. Must be longer than the HTTP attempt timeout (plus token
    /// fetch and the save after it), so only a crash lets it expire.
    /// </summary>
    public TimeSpan SubmissionLease { get; init; } = TimeSpan.FromSeconds(30);

    [Range(1, 50)]
    public int MaxEligibilityAttempts { get; init; } = 5;

    [Range(1, 50)]
    public int MaxSubmissionAttempts { get; init; } = 5;

    [Range(1, 100)]
    public int MaxReconciliationAttempts { get; init; } = 10;

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);
}
