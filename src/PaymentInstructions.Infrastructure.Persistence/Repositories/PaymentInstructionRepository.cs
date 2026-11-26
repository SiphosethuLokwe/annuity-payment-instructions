using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Sql;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

internal sealed class PaymentInstructionRepository(PaymentInstructionsDbContext db) : IPaymentInstructionRepository
{
    public async Task AddAsync(PaymentInstruction instruction, CancellationToken cancellationToken) =>
        await db.PaymentInstructions.AddAsync(instruction, cancellationToken);

    public Task<PaymentInstruction?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.PaymentInstructions.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public Task<bool> HasActiveInstructionAsync(string annuityId, CancellationToken cancellationToken) =>
        db.PaymentInstructions.AnyAsync(
            i => i.AnnuityId == annuityId && i.Status != PaymentInstructionStatus.Failed && i.Status != PaymentInstructionStatus.Cancelled,
            cancellationToken);

    public async Task<IReadOnlyList<PaymentInstruction>> LockDueForSubmissionAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        await db.PaymentInstructions
            .FromSqlRaw(InstructionSql.LockDueForSubmission, BatchSize(batchSize), Now(nowUtc))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PaymentInstruction>> LockDueForReconciliationAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        await db.PaymentInstructions
            .FromSqlRaw(InstructionSql.LockDueForReconciliation, BatchSize(batchSize), Now(nowUtc))
            .ToListAsync(cancellationToken);

    private static SqlParameter BatchSize(int batchSize) => new("@batchSize", System.Data.SqlDbType.Int) { Value = batchSize };

    private static SqlParameter Now(DateTime nowUtc) => new("@nowUtc", System.Data.SqlDbType.DateTime2) { Value = nowUtc };
}
