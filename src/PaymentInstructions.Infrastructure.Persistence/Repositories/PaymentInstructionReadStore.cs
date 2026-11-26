using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Application.Constants;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Infrastructure.Persistence.Context;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

internal sealed class PaymentInstructionReadStore(PaymentInstructionsDbContext db) : IPaymentInstructionReadStore
{
    public async Task<PaymentInstructionView?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        PaymentInstruction? instruction = await db.PaymentInstructions.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
        return instruction is null ? null : ToView(instruction);
    }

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

    public Task<DateTime?> GetOldestUnknownSinceAsync(CancellationToken cancellationToken) =>
        db.PaymentInstructions
            .AsNoTracking()
            .Where(i => i.Status == PaymentInstructionStatus.Unknown)
            .OrderBy(i => i.UpdatedAtUtc)
            .Select(i => (DateTime?)i.UpdatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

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
