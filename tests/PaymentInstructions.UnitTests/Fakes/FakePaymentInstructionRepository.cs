using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Repository;

namespace PaymentInstructions.UnitTests.Fakes;

internal sealed class FakePaymentInstructionRepository : IPaymentInstructionRepository
{
    public List<PaymentInstruction> Instructions { get; } = [];

    public Task AddAsync(PaymentInstruction instruction, CancellationToken cancellationToken)
    {
        Instructions.Add(instruction);
        return Task.CompletedTask;
    }

    public Task<PaymentInstruction?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Instructions.Find(i => i.Id == id));

    public Task<bool> HasActiveInstructionAsync(string annuityId, CancellationToken cancellationToken) =>
        Task.FromResult(Instructions.Exists(i =>
            i.AnnuityId == annuityId
            && i.Status is not PaymentInstructionStatus.Failed and not PaymentInstructionStatus.Cancelled));

    public Task<IReadOnlyList<PaymentInstruction>> LockDueForSubmissionAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PaymentInstruction>>([.. Instructions
            .Where(i => i.Status == PaymentInstructionStatus.Pending && i.NextAttemptAtUtc <= nowUtc)
            .Take(batchSize)]);

    public Task<IReadOnlyList<PaymentInstruction>> LockDueForReconciliationAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PaymentInstruction>>([.. Instructions
            .Where(i => (i.Status == PaymentInstructionStatus.Unknown && i.NextAttemptAtUtc <= nowUtc) || i.IsLeaseExpired(nowUtc))
            .Take(batchSize)]);
}
