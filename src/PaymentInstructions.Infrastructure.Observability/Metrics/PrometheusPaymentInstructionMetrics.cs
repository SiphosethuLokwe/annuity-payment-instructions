using PaymentInstructions.Domain.Observability.Metrics;
using Prometheus;

namespace PaymentInstructions.Infrastructure.Observability.Metrics;

/// <summary>prometheus-net implementation. Every series a failure path increments is created at 0 on start-up.</summary>
/// <remarks>
/// Counters only go up (totals); gauges are a current value (backlog, age, circuit open); the histogram records
/// Payment Service call durations in buckets so dashboards can show p95/p99. Each method is one line: the names,
/// labels and help texts live in the constructor, and the label values in <c>MetricOutcomes</c> and
/// <c>WorkerNames</c>, so dashboards and alerts can rely on them.
/// </remarks>
internal sealed class PrometheusPaymentInstructionMetrics : IPaymentInstructionMetrics
{
    private readonly Counter _inboxReceived;
    private readonly Counter _inboxProcessed;
    private readonly Counter _submissions;
    private readonly Counter _reconciliations;
    private readonly Counter _manualReview;
    private readonly Counter _manualReviewDecisions;
    private readonly Counter _cancellations;
    private readonly Counter _outboxPublished;
    private readonly Counter _outboxPublishFailures;
    private readonly Gauge _outboxOldestAge;
    private readonly Counter _archived;
    private readonly Gauge _archiveLastSuccess;
    private readonly Counter _workerFailures;
    private readonly Gauge _instructionsByStatus;
    private readonly Gauge _oldestUnknownAge;
    private readonly Histogram _paymentServiceDuration;
    private readonly Gauge _circuitOpen;
    private readonly Counter _consumerErrors;

    /// <summary>Creates every metric once, with its name, help text and labels, then pre-creates the series.</summary>
    public PrometheusPaymentInstructionMetrics(IMetricFactory factory)
    {
        _inboxReceived = factory.CreateCounter(MetricNames.InboxMessagesReceived, "Activation messages read from Kafka, by outcome.", [MetricNames.OutcomeLabel]);
        _inboxProcessed = factory.CreateCounter(MetricNames.InboxMessagesProcessed, "Inbox messages processed by the instruction creator, by outcome.", [MetricNames.OutcomeLabel]);
        _submissions = factory.CreateCounter(MetricNames.Submissions, "Submissions to the Payment Service, by outcome.", [MetricNames.OutcomeLabel]);
        _reconciliations = factory.CreateCounter(MetricNames.Reconciliations, "Status checks of Unknown instructions, by outcome.", [MetricNames.OutcomeLabel]);
        _manualReview = factory.CreateCounter(MetricNames.ManualReview, "Instructions moved to ManualReview, by stage.", [MetricNames.StageLabel]);
        _manualReviewDecisions = factory.CreateCounter(MetricNames.ManualReviewDecisions, "Operator decisions on ManualReview instructions, by decision and outcome.", [MetricNames.DecisionLabel, MetricNames.OutcomeLabel]);
        _cancellations = factory.CreateCounter(MetricNames.Cancellations, "Operator cancel requests, by outcome.", [MetricNames.OutcomeLabel]);
        _outboxPublished = factory.CreateCounter(MetricNames.OutboxPublished, "Outbox events published to Kafka.");
        _outboxPublishFailures = factory.CreateCounter(MetricNames.OutboxPublishFailures, "Outbox events Kafka did not acknowledge.");
        _outboxOldestAge = factory.CreateGauge(MetricNames.OutboxOldestUnpublishedAge, "Age of the oldest unpublished outbox event.");
        _archived = factory.CreateCounter(MetricNames.ArchiveRowsMoved, "Rows moved to the archive schema, by table.", [MetricNames.TableLabel]);
        _archiveLastSuccess = factory.CreateGauge(MetricNames.ArchiveLastSuccess, "Unix time of the last successful archive run.");
        _workerFailures = factory.CreateCounter(MetricNames.WorkerFailures, "Worker iterations that failed, by worker.", [MetricNames.WorkerLabel]);
        _instructionsByStatus = factory.CreateGauge(MetricNames.InstructionsByStatus, "Payment instructions per status.", [MetricNames.StatusLabel]);
        _oldestUnknownAge = factory.CreateGauge(MetricNames.OldestUnknownAge, "How long the oldest Unknown instruction has been Unknown.");
        _paymentServiceDuration = factory.CreateHistogram(
            MetricNames.PaymentServiceRequestDuration,
            "Payment Service call duration, by operation and outcome.",
            new HistogramConfiguration { LabelNames = [MetricNames.OperationLabel, MetricNames.OutcomeLabel], Buckets = Histogram.ExponentialBuckets(0.01, 2, 12) });
        _circuitOpen = factory.CreateGauge(MetricNames.CircuitBreakerOpen, "1 while the Payment Service circuit breaker is open.");
        _consumerErrors = factory.CreateCounter(MetricNames.ConsumerErrors, "Errors in the activation consumer loop.");

        PreCreateSeries();
    }

    /// <summary>A Kafka message reached the inbox: saved, or a duplicate. Called by <c>AnnuityActivatedHandler</c>.</summary>
    public void RecordInboxReceived(string outcome) => _inboxReceived.WithLabels(outcome).Inc();

    /// <summary>The instruction creator finished an inbox message: created, rejected, retry, failed or error.</summary>
    public void RecordInboxProcessed(string outcome) => _inboxProcessed.WithLabels(outcome).Inc();

    /// <summary>One submission attempt finished, by outcome (including <c>lease_lost</c>). Called by the submit job.</summary>
    public void RecordSubmission(string outcome) => _submissions.WithLabels(outcome).Inc();

    /// <summary>One status check finished, by outcome. Called by the reconciliation job.</summary>
    public void RecordReconciliation(string outcome) => _reconciliations.WithLabels(outcome).Inc();

    /// <summary>An instruction went to ManualReview, by the stage that gave up (submission or reconciliation).</summary>
    public void RecordManualReview(string stage) => _manualReview.WithLabels(stage).Inc();

    /// <summary>An operator's decision on a ManualReview instruction, and whether it was applied, refused or conflicted.</summary>
    public void RecordManualReviewDecision(string decision, string outcome) => _manualReviewDecisions.WithLabels(decision, outcome).Inc();

    /// <summary>An operator cancel request: applied (cancelled now), cancel_requested (sent to the Payment Service), refused or conflicted.</summary>
    public void RecordCancellation(string outcome) => _cancellations.WithLabels(outcome).Inc();

    /// <summary>One outbox event was acknowledged by Kafka.</summary>
    public void RecordOutboxPublished() => _outboxPublished.Inc();

    /// <summary>One outbox event could not be published; it stays in the outbox and is retried.</summary>
    public void RecordOutboxPublishFailure() => _outboxPublishFailures.Inc();

    /// <summary>
    /// How old the oldest unsent outbox event is. Growing means events are stuck (Kafka down): other systems are
    /// not hearing about status changes.
    /// </summary>
    public void SetOutboxOldestUnpublishedAge(double seconds) => _outboxOldestAge.Set(seconds);

    /// <summary>Adds the number of rows the archive job moved, by table.</summary>
    public void RecordArchived(string table, int rows) => _archived.WithLabels(table).Inc(rows);

    /// <summary>
    /// When the archive last ran successfully, as Unix time. An alert can fire if it's more than a day old, which a
    /// counter couldn't show.
    /// </summary>
    public void SetArchiveLastSuccess(DateTime atUtc) => _archiveLastSuccess.Set(new DateTimeOffset(atUtc, TimeSpan.Zero).ToUnixTimeSeconds());

    /// <summary>A job's run failed with an unexpected error (for example the database is down), by job name.</summary>
    public void RecordWorkerFailure(string worker) => _workerFailures.WithLabels(worker).Inc();

    /// <summary>How many instructions are in each status right now. Set by <c>StatusGaugeWorker</c>.</summary>
    public void SetInstructionsByStatus(string status, int count) => _instructionsByStatus.WithLabels(status).Set(count);

    /// <summary>
    /// How long the oldest Unknown instruction has been waiting for an answer. Set by <c>StatusGaugeWorker</c>; a
    /// growing value means a pensioner may be waiting on a payment nobody has confirmed.
    /// </summary>
    public void SetOldestUnknownAge(double seconds) => _oldestUnknownAge.Set(seconds);

    /// <summary>
    /// How long one Payment Service call took, by operation (submit or status) and outcome. Called by
    /// <c>PaymentServiceClient</c>.
    /// </summary>
    public void RecordPaymentServiceCall(string operation, string outcome, double seconds) =>
        _paymentServiceDuration.WithLabels(operation, outcome).Observe(seconds);

    /// <summary>1 while the Payment Service circuit breaker is open, 0 otherwise. Set by the pipeline in <c>PaymentServiceRegistration</c>.</summary>
    public void SetCircuitBreakerOpen(bool open) => _circuitOpen.Set(open ? 1 : 0);

    /// <summary>A Kafka consumer error (connection, broker, consume). Called by <c>ActivationConsumerWorker</c>.</summary>
    public void RecordConsumerError() => _consumerErrors.Inc();

    /// <summary>
    /// Creates each known label combination at 0 when the app starts.
    /// </summary>
    /// <remarks>
    /// A Prometheus series doesn't exist until it is first used, and an alert like "errors went up" needs a starting
    /// value: without this, the first failure would appear from nowhere and <c>rate()</c> or <c>increase()</c> would
    /// miss it. Calling <c>WithLabels</c> without <c>Inc</c> is enough to create the series.
    /// </remarks>
    private void PreCreateSeries()
    {
        foreach (string outcome in new[] { MetricOutcomes.Saved, MetricOutcomes.Duplicate })
        {
            _inboxReceived.WithLabels(outcome);
        }

        foreach (string outcome in new[] { MetricOutcomes.Created, MetricOutcomes.Rejected, MetricOutcomes.Retry, MetricOutcomes.Failed, MetricOutcomes.Error })
        {
            _inboxProcessed.WithLabels(outcome);
        }

        foreach (string outcome in new[] { MetricOutcomes.Succeeded, MetricOutcomes.Rejected, MetricOutcomes.TransientFailure, MetricOutcomes.Unknown, MetricOutcomes.LeaseLost, MetricOutcomes.Error })
        {
            _submissions.WithLabels(outcome);
        }

        foreach (string outcome in new[] { MetricOutcomes.Succeeded, MetricOutcomes.Failed, MetricOutcomes.NotReceived, MetricOutcomes.Inconclusive, MetricOutcomes.LeaseExpired, MetricOutcomes.Error, MetricOutcomes.CancelConfirmed, MetricOutcomes.CancelRefused, MetricOutcomes.CancelNotLive })
        {
            _reconciliations.WithLabels(outcome);
        }

        _manualReview.WithLabels(MetricOutcomes.StageSubmission);
        _manualReview.WithLabels(MetricOutcomes.StageReconciliation);
        foreach (string decision in new[] { MetricOutcomes.DecisionResend, MetricOutcomes.DecisionMarkSucceeded, MetricOutcomes.DecisionCancel })
        {
            foreach (string outcome in new[] { MetricOutcomes.Applied, MetricOutcomes.Refused, MetricOutcomes.Conflict })
            {
                _manualReviewDecisions.WithLabels(decision, outcome);
            }
        }

        foreach (string outcome in new[] { MetricOutcomes.Applied, MetricOutcomes.Refused, MetricOutcomes.Conflict, MetricOutcomes.CancelRequested, MetricOutcomes.Rejected })
        {
            _cancellations.WithLabels(outcome);
        }

        _archived.WithLabels(MetricOutcomes.TableInbox);
        _archived.WithLabels(MetricOutcomes.TableOutbox);

        foreach (string worker in new[] { WorkerNames.ActivationConsumer, WorkerNames.InstructionCreator, WorkerNames.InstructionSubmitter, WorkerNames.InstructionReconciler, WorkerNames.OutboxPublisher, WorkerNames.ArchiveJob })
        {
            _workerFailures.WithLabels(worker);
        }
    }
}
