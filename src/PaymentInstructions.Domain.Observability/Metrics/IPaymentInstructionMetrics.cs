namespace PaymentInstructions.Domain.Observability.Metrics;

/// <summary>Every path that saves, skips, rejects or fails a unit of work is counted here, not only logged.</summary>
public interface IPaymentInstructionMetrics
{
    void RecordInboxReceived(string outcome);

    void RecordInboxProcessed(string outcome);

    void RecordSubmission(string outcome);

    void RecordReconciliation(string outcome);

    void RecordManualReview(string stage);

    /// <summary>An operator decision on a ManualReview instruction: applied, refused (not in review) or conflict.</summary>
    void RecordManualReviewDecision(string decision, string outcome);

    void RecordOutboxPublished();

    void RecordOutboxPublishFailure();

    void SetOutboxOldestUnpublishedAge(double seconds);

    void RecordArchived(string table, int rows);

    void SetArchiveLastSuccess(DateTime atUtc);

    void RecordWorkerFailure(string worker);

    void SetInstructionsByStatus(string status, int count);

    void SetOldestUnknownAge(double seconds);

    void RecordPaymentServiceCall(string operation, string outcome, double seconds);

    void SetCircuitBreakerOpen(bool open);

    void RecordConsumerError();
}
