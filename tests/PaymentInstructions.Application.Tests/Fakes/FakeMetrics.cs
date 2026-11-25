using PaymentInstructions.Application.Abstractions;

namespace PaymentInstructions.Application.Tests.Fakes;

internal sealed class FakeMetrics : IPaymentInstructionMetrics
{
    public Dictionary<string, int> Counts { get; } = [];

    public double? OutboxOldestUnpublishedAge { get; private set; }

    public DateTime? ArchiveLastSuccess { get; private set; }

    public int Count(string key) => Counts.GetValueOrDefault(key);

    public void RecordInboxReceived(string outcome) => Increment($"inbox_received:{outcome}");

    public void RecordInboxProcessed(string outcome) => Increment($"inbox_processed:{outcome}");

    public void RecordSubmission(string outcome) => Increment($"submission:{outcome}");

    public void RecordReconciliation(string outcome) => Increment($"reconciliation:{outcome}");

    public void RecordManualReview(string stage) => Increment($"manual_review:{stage}");

    public void RecordOutboxPublished() => Increment("outbox_published");

    public void RecordOutboxPublishFailure() => Increment("outbox_failure");

    public void SetOutboxOldestUnpublishedAge(double seconds) => OutboxOldestUnpublishedAge = seconds;

    public void RecordArchived(string table, int rows) => Counts[$"archived:{table}"] = Count($"archived:{table}") + rows;

    public void SetArchiveLastSuccess(DateTime atUtc) => ArchiveLastSuccess = atUtc;

    public void RecordWorkerFailure(string worker) => Increment($"worker_failure:{worker}");

    private void Increment(string key) => Counts[key] = Count(key) + 1;
}
