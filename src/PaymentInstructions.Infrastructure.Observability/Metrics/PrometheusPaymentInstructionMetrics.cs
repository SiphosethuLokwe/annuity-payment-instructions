using PaymentInstructions.Domain.Observability.Metrics;
using Prometheus;

namespace PaymentInstructions.Infrastructure.Observability.Metrics;

/// <summary>prometheus-net implementation. Every series a failure path increments is created at 0 on start-up.</summary>
internal sealed class PrometheusPaymentInstructionMetrics : IPaymentInstructionMetrics
{
    private readonly Counter _inboxReceived;
    private readonly Counter _inboxProcessed;
    private readonly Counter _submissions;
    private readonly Counter _reconciliations;
    private readonly Counter _manualReview;
    private readonly Counter _manualReviewDecisions;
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

    public PrometheusPaymentInstructionMetrics(IMetricFactory factory)
    {
        _inboxReceived = factory.CreateCounter(MetricNames.InboxMessagesReceived, "Activation messages read from Kafka, by outcome.", [MetricNames.OutcomeLabel]);
        _inboxProcessed = factory.CreateCounter(MetricNames.InboxMessagesProcessed, "Inbox messages processed by the instruction creator, by outcome.", [MetricNames.OutcomeLabel]);
        _submissions = factory.CreateCounter(MetricNames.Submissions, "Submissions to the Payment Service, by outcome.", [MetricNames.OutcomeLabel]);
        _reconciliations = factory.CreateCounter(MetricNames.Reconciliations, "Status checks of Unknown instructions, by outcome.", [MetricNames.OutcomeLabel]);
        _manualReview = factory.CreateCounter(MetricNames.ManualReview, "Instructions moved to ManualReview, by stage.", [MetricNames.StageLabel]);
        _manualReviewDecisions = factory.CreateCounter(MetricNames.ManualReviewDecisions, "Operator decisions on ManualReview instructions, by decision and outcome.", [MetricNames.DecisionLabel, MetricNames.OutcomeLabel]);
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

    public void RecordInboxReceived(string outcome) => _inboxReceived.WithLabels(outcome).Inc();

    public void RecordInboxProcessed(string outcome) => _inboxProcessed.WithLabels(outcome).Inc();

    public void RecordSubmission(string outcome) => _submissions.WithLabels(outcome).Inc();

    public void RecordReconciliation(string outcome) => _reconciliations.WithLabels(outcome).Inc();

    public void RecordManualReview(string stage) => _manualReview.WithLabels(stage).Inc();

    public void RecordManualReviewDecision(string decision, string outcome) => _manualReviewDecisions.WithLabels(decision, outcome).Inc();

    public void RecordOutboxPublished() => _outboxPublished.Inc();

    public void RecordOutboxPublishFailure() => _outboxPublishFailures.Inc();

    public void SetOutboxOldestUnpublishedAge(double seconds) => _outboxOldestAge.Set(seconds);

    public void RecordArchived(string table, int rows) => _archived.WithLabels(table).Inc(rows);

    public void SetArchiveLastSuccess(DateTime atUtc) => _archiveLastSuccess.Set(new DateTimeOffset(atUtc, TimeSpan.Zero).ToUnixTimeSeconds());

    public void RecordWorkerFailure(string worker) => _workerFailures.WithLabels(worker).Inc();

    public void SetInstructionsByStatus(string status, int count) => _instructionsByStatus.WithLabels(status).Set(count);

    public void SetOldestUnknownAge(double seconds) => _oldestUnknownAge.Set(seconds);

    public void RecordPaymentServiceCall(string operation, string outcome, double seconds) =>
        _paymentServiceDuration.WithLabels(operation, outcome).Observe(seconds);

    public void SetCircuitBreakerOpen(bool open) => _circuitOpen.Set(open ? 1 : 0);

    public void RecordConsumerError() => _consumerErrors.Inc();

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

        foreach (string outcome in new[] { MetricOutcomes.Succeeded, MetricOutcomes.Failed, MetricOutcomes.NotReceived, MetricOutcomes.Inconclusive, MetricOutcomes.LeaseExpired, MetricOutcomes.Error })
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

        _archived.WithLabels(MetricOutcomes.TableInbox);
        _archived.WithLabels(MetricOutcomes.TableOutbox);

        foreach (string worker in new[] { WorkerNames.ActivationConsumer, WorkerNames.InstructionCreator, WorkerNames.InstructionSubmitter, WorkerNames.InstructionReconciler, WorkerNames.OutboxPublisher, WorkerNames.ArchiveJob })
        {
            _workerFailures.WithLabels(worker);
        }
    }
}
