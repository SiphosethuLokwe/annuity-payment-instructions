using PaymentInstructions.Domain.PaymentInstructions;

namespace PaymentInstructions.Application.Abstractions;

public interface IPaymentInstructionRepository
{
    Task AddAsync(PaymentInstruction instruction, CancellationToken cancellationToken);

    Task<PaymentInstruction?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> HasActiveInstructionAsync(string annuityId, CancellationToken cancellationToken);

    /// <summary>Locks due Pending rows (UPDLOCK, READPAST). Must be called inside a unit-of-work transaction.</summary>
    Task<IReadOnlyList<PaymentInstruction>> LockDueForSubmissionAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken);

    /// <summary>Locks due Unknown rows and Submitting rows whose lease has expired. Must be called inside a transaction.</summary>
    Task<IReadOnlyList<PaymentInstruction>> LockDueForReconciliationAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken);
}
