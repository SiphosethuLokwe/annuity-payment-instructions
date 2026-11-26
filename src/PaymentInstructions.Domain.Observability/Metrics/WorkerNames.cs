
namespace PaymentInstructions.Domain.Observability.Metrics;

/// <summary>Recorded as the Actor on audit rows and used as the worker label on metrics.</summary>
public static class WorkerNames
{
    public const string ActivationConsumer = "activation-consumer";
    public const string InstructionCreator = "instruction-creator";
    public const string SubmissionWorker = "submission-worker";
    public const string ReconciliationWorker = "reconciliation-worker";
    public const string OutboxPublisher = "outbox-publisher";
    public const string ArchiveJob = "archive-job";
}
