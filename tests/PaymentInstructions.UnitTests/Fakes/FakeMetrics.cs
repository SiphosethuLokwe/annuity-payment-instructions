using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.UnitTests.Fakes;

/// <summary>
/// Records metrics in a dictionary instead of Prometheus, so tests can assert "one lease_lost was counted". Keys look
/// like <c>submission:lease_lost</c>.
/// </summary>
internal sealed class FakeMetrics : IPaymentInstructionMetrics
{
    public Dictionary<string, int> Counts { get; } = [];

    public double? OutboxOldestUnpublishedAge { get; private set; }

    public DateTime? ArchiveLastSuccess { get; private set; }

    /// <summary>
    /// How many times the given metric key was recorded (0 if never).
    /// </summary>
    public int Count(string key) => Counts.GetValueOrDefault(key);

    public void RecordInboxReceived(string outcome) => Increment($"inbox_received:{outcome}");

    public void RecordInboxProcessed(string outcome) => Increment($"inbox_processed:{outcome}");

    public void RecordSubmission(string outcome) => Increment($"submission:{outcome}");

    public void RecordReconciliation(string outcome) => Increment($"reconciliation:{outcome}");

    public void RecordManualReview(string stage) => Increment($"manual_review:{stage}");

    public void RecordManualReviewDecision(string decision, string outcome) => Increment($"review:{decision}:{outcome}");

    public void RecordCancellation(string outcome) => Increment($"cancel:{outcome}");

    public void RecordOutboxPublished() => Increment("outbox_published");

    public void RecordOutboxPublishFailure() => Increment("outbox_failure");

    public void SetOutboxOldestUnpublishedAge(double seconds) => OutboxOldestUnpublishedAge = seconds;

    public void RecordArchived(string table, int rows) => Counts[$"archived:{table}"] = Count($"archived:{table}") + rows;

    public void SetArchiveLastSuccess(DateTime atUtc) => ArchiveLastSuccess = atUtc;

    public void RecordWorkerFailure(string worker) => Increment($"worker_failure:{worker}");

    public void SetInstructionsByStatus(string status, int count) => Counts[$"by_status:{status}"] = count;

    public void SetOldestUnknownAge(double seconds) => Counts["oldest_unknown"] = (int)seconds;

    public void RecordPaymentServiceCall(string operation, string outcome, double seconds) => Increment($"payment_service:{operation}:{outcome}");

    public void SetCircuitBreakerOpen(bool open) => Counts["circuit_open"] = open ? 1 : 0;

    public void RecordConsumerError() => Increment("consumer_error");

    /// <summary>
    /// Adds 1 to the given key.
    /// </summary>
    private void Increment(string key) => Counts[key] = Count(key) + 1;
}
