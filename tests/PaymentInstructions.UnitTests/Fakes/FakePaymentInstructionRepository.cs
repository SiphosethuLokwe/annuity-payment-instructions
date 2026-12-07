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
    /// The status of the annuity's instruction that isn't Failed or Cancelled (matching the database's filtered unique
    /// index), or null if it has none.
    /// </summary>
    public Task<PaymentInstructionStatus?> GetActiveInstructionStatusAsync(string annuityId, CancellationToken cancellationToken) =>
        Task.FromResult(Instructions
            .Where(i => i.AnnuityId == annuityId && i.Status is not PaymentInstructionStatus.Failed and not PaymentInstructionStatus.Cancelled)
            .Select(i => (PaymentInstructionStatus?)i.Status)
            .FirstOrDefault());

    /// <summary>
    /// Pending instructions that are due, up to the batch size.
    /// </summary>
    public Task<IReadOnlyList<PaymentInstruction>> LockDueForSubmissionAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PaymentInstruction>>([.. Instructions
            .Where(i => i.Status == PaymentInstructionStatus.Pending && i.NextAttemptAtUtc <= nowUtc)
            .Take(batchSize)]);

    /// <summary>
    /// Unknown and CancelRequested instructions that are due, plus Submitting ones whose lease has expired.
    /// </summary>
    public Task<IReadOnlyList<PaymentInstruction>> LockDueForReconciliationAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PaymentInstruction>>([.. Instructions
            .Where(i => (i.Status is PaymentInstructionStatus.Unknown or PaymentInstructionStatus.CancelRequested && i.NextAttemptAtUtc <= nowUtc) || i.IsLeaseExpired(nowUtc))
            .Take(batchSize)]);
}
