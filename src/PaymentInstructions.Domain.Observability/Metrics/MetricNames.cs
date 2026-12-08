namespace PaymentInstructions.Domain.Observability.Metrics;

/// <summary>
/// The Prometheus names of every metric and label, in one place so the code, the dashboards and the alert rules
/// all use the same spelling.
/// </summary>
/// <remarks>
/// Naming follows Prometheus conventions: <c>_total</c> for counters, <c>_seconds</c> for durations and ages.
/// Renaming one breaks the dashboards and alerts under <c>monitoring/</c>.
/// </remarks>
public static class MetricNames
{
    public const string InboxMessagesReceived = "inbox_messages_received_total";
    public const string InboxMessagesProcessed = "inbox_messages_processed_total";
    public const string Submissions = "submissions_total";
    public const string Reconciliations = "reconciliations_total";
    public const string ManualReview = "manual_review_total";
    public const string ManualReviewDecisions = "manual_review_decisions_total";
    public const string Cancellations = "cancellations_total";
    public const string OutboxPublished = "outbox_published_total";
    public const string OutboxPublishFailures = "outbox_publish_failures_total";
    public const string OutboxOldestUnpublishedAge = "outbox_oldest_unpublished_age_seconds";
    public const string ArchiveRowsMoved = "archive_rows_moved_total";
    public const string ArchiveLastSuccess = "archive_last_success_timestamp_seconds";
    public const string WorkerFailures = "worker_failures_total";
    public const string InstructionsByStatus = "instructions_by_status";
    public const string OldestUnknownAge = "oldest_unknown_age_seconds";
    public const string PaymentServiceRequestDuration = "payment_service_request_duration_seconds";
    public const string CircuitBreakerOpen = "circuit_breaker_open";
    public const string ConsumerErrors = "activation_consumer_errors_total";

    // Label names: the extra dimension a metric is split by, for example outcome="succeeded".
    public const string OutcomeLabel = "outcome";
    public const string StageLabel = "stage";
    public const string TableLabel = "table";
    public const string WorkerLabel = "worker";
    public const string StatusLabel = "status";
    public const string OperationLabel = "operation";
    public const string DecisionLabel = "decision";
}
