using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Sql;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

/// <summary>Loads and claims payment instructions for the jobs that change them (tracked, so changes are saved).</summary>
internal sealed class PaymentInstructionRepository(PaymentInstructionsDbContext db) : IPaymentInstructionRepository
{
    /// <summary>Queues a new instruction for the next save.</summary>
    /// <remarks>Called by <c>CreateInstructionFromInboxHandler</c>, in the same save that marks the inbox message Processed.</remarks>
    public async Task AddAsync(PaymentInstruction instruction, CancellationToken cancellationToken) =>
        await db.PaymentInstructions.AddAsync(instruction, cancellationToken);

    /// <summary>Loads one instruction by id for changing, or null.</summary>
    /// <remarks>Called by <c>ResolveManualReviewHandler</c>.</remarks>
    public Task<PaymentInstruction?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.PaymentInstructions.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    /// <summary>The status of the annuity's instruction that isn't Failed or Cancelled, or null if there is none.</summary>
    /// <remarks>
    /// Called by <c>CreateInstructionFromInboxHandler</c> to reject a second activation with a clear reason, or to wait
    /// while a cancel is in progress. The
    /// filtered unique index <c>UX_PaymentInstruction_ActivePerAnnuity</c> is the real guarantee if two arrive at once.
    /// </remarks>
    public Task<PaymentInstructionStatus?> GetActiveInstructionStatusAsync(string annuityId, CancellationToken cancellationToken) =>
        db.PaymentInstructions
            .Where(i => i.AnnuityId == annuityId && i.Status != PaymentInstructionStatus.Failed && i.Status != PaymentInstructionStatus.Cancelled)
            .Select(i => (PaymentInstructionStatus?)i.Status)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Claims up to <paramref name="batchSize"/> Pending instructions that are due, and locks them until the transaction commits.</summary>
    /// <remarks>Called by <c>SubmitDueInstructionsHandler</c> inside <c>ExecuteInTransactionAsync</c>. See <c>InstructionSql.LockDueForSubmission</c>.</remarks>
    public async Task<IReadOnlyList<PaymentInstruction>> LockDueForSubmissionAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        await db.PaymentInstructions
            .FromSqlRaw(InstructionSql.LockDueForSubmission, BatchSize(batchSize), Now(nowUtc))
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Claims up to <paramref name="batchSize"/> instructions that need a status check: Unknown and due, or Submitting
    /// with an expired lease (a worker died mid-send).
    /// </summary>
    /// <remarks>Called by <c>ReconcileInstructionsHandler</c> inside <c>ExecuteInTransactionAsync</c>. See <c>InstructionSql.LockDueForReconciliation</c>.</remarks>
    public async Task<IReadOnlyList<PaymentInstruction>> LockDueForReconciliationAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        await db.PaymentInstructions
            .FromSqlRaw(InstructionSql.LockDueForReconciliation, BatchSize(batchSize), Now(nowUtc))
            .ToListAsync(cancellationToken);

    /// <summary>The <c>@batchSize</c> parameter, typed as int.</summary>
    private static SqlParameter BatchSize(int batchSize) => new("@batchSize", System.Data.SqlDbType.Int) { Value = batchSize };

    /// <summary>The <c>@nowUtc</c> parameter, typed as datetime2 to match the columns (so the index can be used).</summary>
    private static SqlParameter Now(DateTime nowUtc) => new("@nowUtc", System.Data.SqlDbType.DateTime2) { Value = nowUtc };
}
