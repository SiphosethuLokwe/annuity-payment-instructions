using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>
/// Settings shared by the polling jobs (<c>Processing</c> section): batch size, claim and lease times, and how many
/// attempts before a person has to look.
/// </summary>
/// <remarks>
/// Read by the job workers (poll interval) and by <c>CreateInstructionFromInboxHandler</c>,
/// <c>SubmitDueInstructionsHandler</c> and <c>ReconcileInstructionsHandler</c>.
/// </remarks>
public sealed record ProcessingOptions
{
    public const string SectionName = "Processing";

    /// <summary>How many rows one job claims per poll.</summary>
    [Range(1, 500)]
    public int BatchSize { get; init; } = 20;

    /// <summary>How long a claimed row is kept away from other workers while it is processed.</summary>
    public TimeSpan ClaimDuration { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Submitting lease, renewed just before each call. Must be longer than the HTTP attempt timeout (plus token
    /// fetch and the save after it), so only a crash lets it expire.
    /// </summary>
    public TimeSpan SubmissionLease { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Tries at the eligibility check while the annuity system is down, before the inbox message is Failed.</summary>
    [Range(1, 50)]
    public int MaxEligibilityAttempts { get; init; } = 5;

    /// <summary>Sends of one instruction before it goes to ManualReview instead of Pending.</summary>
    [Range(1, 50)]
    public int MaxSubmissionAttempts { get; init; } = 5;

    /// <summary>Inconclusive status checks of one instruction before it goes to ManualReview.</summary>
    [Range(1, 100)]
    public int MaxReconciliationAttempts { get; init; } = 10;

    /// <summary>How often each job asks the database "what's due now?".</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);
}
