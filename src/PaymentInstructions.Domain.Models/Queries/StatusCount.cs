namespace PaymentInstructions.Domain.Models.Queries;

/// <summary>How many instructions are in one status right now.</summary>
/// <remarks>
/// Produced by <c>PaymentInstructionReadStore.CountByStatusAsync</c>, which returns every status (with 0 when there
/// are none). <c>StatusGaugeWorker</c> turns these into the <c>instructions_by_status</c> metric for the dashboards.
/// </remarks>
public sealed record StatusCount
{
    public required string Status { get; init; }

    public required int Count { get; init; }
}
