namespace PaymentInstructions.Domain.Observability.Metrics;

/// <summary>Every path that saves, skips, rejects or fails a unit of work is counted here, not only logged.</summary>
/// <remarks>
/// Implemented by <c>PrometheusPaymentInstructionMetrics</c>; the metric names are in <see cref="MetricNames"/> and
/// the label values in <see cref="MetricOutcomes"/>. Counters ("Record...") only go up; gauges ("Set...") hold the
/// latest value. Grafana dashboards and alerts read them.
/// </remarks>
public interface IPaymentInstructionMetrics
{
    /// <summary>Counts a Kafka message reaching the inbox: <c>saved</c> or <c>duplicate</c>. Called by <c>AnnuityActivatedHandler</c>.</summary>
    void RecordInboxReceived(string outcome);

    /// <summary>
    /// Counts what the inbox job did with a message: created, rejected, retry, failed, duplicate or error.
    /// Called by <c>CreateInstructionFromInboxHandler</c>.
    /// </summary>
    void RecordInboxProcessed(string outcome);

    /// <summary>
    /// Counts the result of a submission: succeeded, rejected, transient_failure, unknown, lease_lost or error.
    /// Called by <c>SubmitDueInstructionsHandler</c>.
    /// </summary>
    void RecordSubmission(string outcome);

    /// <summary>
    /// Counts the result of a status check: succeeded, failed, not_received, inconclusive, lease_expired or error.
    /// Called by <c>ReconcileInstructionsHandler</c>.
    /// </summary>
    void RecordReconciliation(string outcome);

    /// <summary>
    /// Counts an instruction going to ManualReview, labelled with where it gave up: <c>submission</c> or
    /// <c>reconciliation</c>. This should be rare, so it is worth watching on the dashboard.
    /// </summary>
    void RecordManualReview(string stage);

    /// <summary>An operator decision on a ManualReview instruction: applied, refused (not in review) or conflict.</summary>
    void RecordManualReviewDecision(string decision, string outcome);

    /// <summary>
    /// An operator cancel request: applied (cancelled at once), cancel_requested (Succeeded, sent to the Payment Service),
    /// refused (Submitting, Unknown, already CancelRequested, or final), conflict (row changed meanwhile) or rejected
    /// (invalid request). Called by <c>CancelInstructionHandler</c> and the cancel endpoint.
    /// </summary>
    void RecordCancellation(string outcome);

    /// <summary>Counts one event confirmed by Kafka. Called by <c>PublishOutboxHandler</c>.</summary>
    void RecordOutboxPublished();

    /// <summary>Counts one failed send to Kafka (the batch stops and retries next run). Called by <c>PublishOutboxHandler</c>.</summary>
    void RecordOutboxPublishFailure();

    /// <summary>
    /// Sets how old the oldest unsent event is, in seconds (0 when nothing is waiting). If it keeps growing,
    /// publishing is stuck. Set by <c>PublishOutboxHandler</c> after each run.
    /// </summary>
    void SetOutboxOldestUnpublishedAge(double seconds);

    /// <summary>Counts rows moved to the archive, per table (inbox, rejected_inbox, outbox). Called by <c>ArchiveFinishedMessagesHandler</c>.</summary>
    void RecordArchived(string table, int rows);

    /// <summary>Sets the time of the last archive run that finished. An alert fires if it gets too old.</summary>
    void SetArchiveLastSuccess(DateTime atUtc);

    /// <summary>
    /// Counts a background job run that failed as a whole (for example the database was down during the claim),
    /// labelled with the worker name from <see cref="WorkerNames"/>.
    /// </summary>
    void RecordWorkerFailure(string worker);

    /// <summary>Sets how many instructions are in one status right now. Set by <c>StatusGaugeWorker</c>.</summary>
    void SetInstructionsByStatus(string status, int count);

    /// <summary>
    /// Sets how long, in seconds, the longest-waiting Unknown instruction has been waiting (0 if none).
    /// Set by <c>StatusGaugeWorker</c>.
    /// </summary>
    void SetOldestUnknownAge(double seconds);

    /// <summary>
    /// Records one call to the Payment Service: which call (submit or status), its outcome and how long it took.
    /// Called by <c>PaymentServiceClient</c>.
    /// </summary>
    void RecordPaymentServiceCall(string operation, string outcome, double seconds);

    /// <summary>
    /// Sets 1 while the circuit breaker is open (calls to the Payment Service are stopped for a while because too
    /// many failed), 0 when it closes. Set from the Polly callbacks in <c>PaymentServiceRegistration</c>.
    /// </summary>
    void SetCircuitBreakerOpen(bool open);

    /// <summary>Counts an error in the Kafka consumer loop itself. Called by <c>ActivationConsumerWorker</c>.</summary>
    void RecordConsumerError();
}
