using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Application.Constants;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Infrastructure.Persistence.Context;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

/// <summary>
/// Read-only queries for the status API and the metrics. Uses <c>AsNoTracking</c> everywhere: nothing read here is
/// ever saved, so EF doesn't need to track changes. Returns views (plain data), never the entity itself.
/// </summary>
internal sealed class PaymentInstructionReadStore(PaymentInstructionsDbContext db) : IPaymentInstructionReadStore
{
    /// <summary>One instruction as a view, or null if the id doesn't exist.</summary>
    /// <remarks>Called by <c>StatusEndpoints</c> (GET by id) and <c>ManualReviewEndpoints</c> (the result after a decision).</remarks>
    public async Task<PaymentInstructionView?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        PaymentInstruction? instruction = await db.PaymentInstructions.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
        return instruction is null ? null : ToView(instruction);
    }

    /// <summary>An annuity's instructions, newest first, at most <paramref name="maxResults"/>.</summary>
    /// <remarks>Called by <c>StatusEndpoints</c> (GET ?annuityId=). There is no index on <c>AnnuityId</c> + <c>CreatedAtUtc</c> yet, so this scans.</remarks>
    public async Task<IReadOnlyList<PaymentInstructionView>> ListByAnnuityAsync(string annuityId, int maxResults, CancellationToken cancellationToken)
    {
        List<PaymentInstruction> instructions = await db.PaymentInstructions
            .AsNoTracking()
            .Where(i => i.AnnuityId == annuityId)
            .OrderByDescending(i => i.CreatedAtUtc)
            .Take(maxResults)
            .ToListAsync(cancellationToken);
        return [.. instructions.Select(ToView)];
    }

    /// <summary>
    /// Every status change of one instruction, in order, from the audit table. Null if the instruction doesn't exist
    /// (so the API can return 404 rather than an empty list).
    /// </summary>
    /// <remarks>Called by <c>StatusEndpoints</c> (GET /{id}/history).</remarks>
    public async Task<IReadOnlyList<StatusHistoryEntry>?> GetHistoryAsync(Guid id, CancellationToken cancellationToken)
    {
        bool exists = await db.PaymentInstructions.AnyAsync(i => i.Id == id, cancellationToken);
        if (!exists)
        {
            return null;
        }

        var rows = await db.Audit
            .AsNoTracking()
            .Where(a => a.PaymentInstructionId == id)
            .OrderBy(a => a.StatusVersion)
            .Select(a => new { a.FromStatus, a.ToStatus, a.StatusVersion, a.Reason, a.Actor, a.TraceId, a.OccurredAtUtc })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(a => new StatusHistoryEntry
        {
            FromStatus = a.FromStatus?.ToString(),
            ToStatus = a.ToStatus.ToString(),
            StatusVersion = a.StatusVersion,
            Reason = a.Reason,
            Actor = a.Actor,
            TraceId = a.TraceId,
            OccurredAtUtc = a.OccurredAtUtc,
        })];
    }

    /// <summary>How many instructions are in each status, including a 0 for statuses with none.</summary>
    /// <remarks>
    /// Called by <c>StatusGaugeWorker</c> for the per-status gauge. The zeros matter: without them a gauge would keep
    /// its last value after the count drops to nothing.
    /// </remarks>
    public async Task<IReadOnlyList<StatusCount>> CountByStatusAsync(CancellationToken cancellationToken)
    {
        var counts = await db.PaymentInstructions
            .AsNoTracking()
            .GroupBy(i => i.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return [.. Enum.GetValues<PaymentInstructionStatus>().Select(status => new StatusCount
        {
            Status = status.ToString(),
            Count = counts.FirstOrDefault(c => c.Status == status)?.Count ?? 0,
        })];
    }

    /// <summary>The oldest <c>UpdatedAtUtc</c> among Unknown instructions, or null if there are none.</summary>
    /// <remarks>
    /// Called by <c>StatusGaugeWorker</c> for the "oldest Unknown age" metric. Note: an inconclusive status check also
    /// updates <c>UpdatedAtUtc</c>, so this is the time since the last check, not since the instruction became Unknown.
    /// </remarks>
    public Task<DateTime?> GetOldestUnknownSinceAsync(CancellationToken cancellationToken) =>
        db.PaymentInstructions
            .AsNoTracking()
            .Where(i => i.Status == PaymentInstructionStatus.Unknown)
            .OrderBy(i => i.UpdatedAtUtc)
            .Select(i => (DateTime?)i.UpdatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Copies the fields the API shows. Leaves out internal ones such as the lease, row version and bank account.</summary>
    private static PaymentInstructionView ToView(PaymentInstruction instruction) => new()
    {
        Id = instruction.Id,
        Reference = instruction.Reference,
        AnnuityId = instruction.AnnuityId,
        Status = instruction.Status.ToString(),
        StatusVersion = instruction.StatusVersion,
        Amount = instruction.Amount,
        Currency = instruction.Currency,
        Frequency = PaymentFrequencyCodes.ToCode(instruction.Frequency),
        PaymentDay = instruction.PaymentDay,
        SubmissionAttempts = instruction.SubmissionAttempts,
        ReconciliationAttempts = instruction.ReconciliationAttempts,
        ExternalPaymentId = instruction.ExternalPaymentId,
        LastErrorCode = instruction.LastErrorCode,
        CreatedAtUtc = instruction.CreatedAtUtc,
        UpdatedAtUtc = instruction.UpdatedAtUtc,
    };
}
