namespace PaymentInstructions.Domain.Observability.Metrics;

/// <summary>
/// The allowed label values for the metrics, so every caller spells them the same way and the dashboards can
/// rely on them. Grouped by which label they are used with.
/// </summary>
public static class MetricOutcomes
{
    // Outcome values (label "outcome") for the inbox, submission and reconciliation counters.
    public const string Saved = "saved";
    public const string Duplicate = "duplicate";
    public const string Created = "created";
    public const string Rejected = "rejected";
    public const string Retry = "retry";
    public const string Failed = "failed";
    public const string Succeeded = "succeeded";
    public const string TransientFailure = "transient_failure";
    public const string Unknown = "unknown";
    public const string NotReceived = "not_received";
    public const string Inconclusive = "inconclusive";
    public const string LeaseExpired = "lease_expired";
    public const string CancelConfirmed = "cancel_confirmed";
    public const string CancelRefused = "cancel_refused";
    public const string CancelNotFound = "cancel_not_found";
    public const string CancelRequested = "cancel_requested";
    public const string LeaseLost = "lease_lost";
    public const string Conflict = "conflict";
    public const string Error = "error";

    // Results of an operator decision (RecordManualReviewDecision).
    public const string Applied = "applied";
    public const string Refused = "refused";

    // The operator decisions themselves (label "decision").
    public const string DecisionResend = "resend";
    public const string DecisionMarkSucceeded = "mark_succeeded";
    public const string DecisionCancel = "cancel";

    // Where an instruction gave up and went to ManualReview (label "stage").
    public const string StageSubmission = "submission";
    public const string StageReconciliation = "reconciliation";

    // Which table rows were archived from (label "table").
    public const string TableInbox = "inbox";
    public const string TableRejectedInbox = "rejected_inbox";
    public const string TableOutbox = "outbox";
}
