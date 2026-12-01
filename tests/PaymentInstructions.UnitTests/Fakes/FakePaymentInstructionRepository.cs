using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Repository;

namespace PaymentInstructions.UnitTests.Fakes;

/// <summary>
/// An in-memory list of instructions with the same "what's due" rules as the real repository's SQL, without the
/// locking (the SQL Server tests cover that).
/// </summary>
internal sealed class FakePaymentInstructionRepository : IPaymentInstructionRepository
{
    public List<PaymentInstruction> Instructions { get; } = [];

    /// <summary>
    /// Adds the instruction to the list.
    /// </summary>
    public Task AddAsync(PaymentInstruction instruction, CancellationToken cancellationToken)
    {
        Instructions.Add(instruction);
        return Task.CompletedTask;
    }

    /// <summary>
    /// An instruction by id.
    /// </summary>
    public Task<PaymentInstruction?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Instructions.Find(i => i.Id == id));

    /// <summary>
    /// True if the annuity has an instruction that isn't Failed or Cancelled, matching the database's filtered unique
    /// index.
    /// </summary>
    public Task<bool> HasActiveInstructionAsync(string annuityId, CancellationToken cancellationToken) =>
        Task.FromResult(Instructions.Exists(i =>
            i.AnnuityId == annuityId
            && i.Status is not PaymentInstructionStatus.Failed and not PaymentInstructionStatus.Cancelled));

    /// <summary>
    /// Pending instructions that are due, up to the batch size.
    /// </summary>
    public Task<IReadOnlyList<PaymentInstruction>> LockDueForSubmissionAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PaymentInstruction>>([.. Instructions
            .Where(i => i.Status == PaymentInstructionStatus.Pending && i.NextAttemptAtUtc <= nowUtc)
            .Take(batchSize)]);

    /// <summary>
    /// Unknown instructions that are due, plus Submitting ones whose lease has expired.
    /// </summary>
    public Task<IReadOnlyList<PaymentInstruction>> LockDueForReconciliationAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PaymentInstruction>>([.. Instructions
            .Where(i => (i.Status == PaymentInstructionStatus.Unknown && i.NextAttemptAtUtc <= nowUtc) || i.IsLeaseExpired(nowUtc))
            .Take(batchSize)]);
}
