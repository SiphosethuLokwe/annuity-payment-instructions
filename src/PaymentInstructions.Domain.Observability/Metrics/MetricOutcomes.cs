namespace PaymentInstructions.Domain.Observability.Metrics;

public static class MetricOutcomes
{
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
    public const string LeaseLost = "lease_lost";
    public const string Conflict = "conflict";
    public const string Error = "error";

    public const string Applied = "applied";
    public const string Refused = "refused";

    public const string DecisionResend = "resend";
    public const string DecisionMarkSucceeded = "mark_succeeded";
    public const string DecisionCancel = "cancel";

    public const string StageSubmission = "submission";
    public const string StageReconciliation = "reconciliation";

    public const string TableInbox = "inbox";
    public const string TableRejectedInbox = "rejected_inbox";
    public const string TableOutbox = "outbox";
}
