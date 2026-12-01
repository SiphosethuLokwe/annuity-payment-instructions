
namespace PaymentInstructions.Domain.Observability.Metrics;

/// <summary>Recorded as the Actor on audit rows and used as the worker label on metrics.</summary>
/// <remarks>
/// So in the history API or the audit table you can tell which background job made each change, and an operator's
/// name for the manual ones.
/// </remarks>
public static class WorkerNames
{
    public const string ActivationConsumer = "activation-consumer";
    public const string InstructionCreator = "instruction-creator";
    public const string InstructionSubmitter = "instruction-submitter";
    public const string InstructionReconciler = "instruction-reconciler";
    public const string OutboxPublisher = "outbox-publisher";
    public const string ArchiveJob = "archive-job";
    public const string StatusGauges = "status-gauges";

    public static IReadOnlyList<string> All { get; } =
        [ActivationConsumer, InstructionCreator, InstructionSubmitter, InstructionReconciler, OutboxPublisher, ArchiveJob, StatusGauges];
}
