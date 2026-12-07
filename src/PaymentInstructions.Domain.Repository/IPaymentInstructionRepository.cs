using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Repository;

/// <summary>
/// Loads and stages payment instructions that are going to be changed (the write side). Like every repository here,
/// it only stages changes; the unit of work saves them.
/// </summary>
/// <remarks>Implemented by <c>PaymentInstructionRepository</c>. For read-only API queries see <see cref="IPaymentInstructionReadStore"/>.</remarks>
public interface IPaymentInstructionRepository
{
    /// <summary>Stages a new instruction. Called by <c>CreateInstructionFromInboxHandler</c>; written on the next save.</summary>
    Task AddAsync(PaymentInstruction instruction, CancellationToken cancellationToken);

    /// <summary>Loads one instruction to change it, or null. Used by <c>ResolveManualReviewHandler</c> for an operator decision.</summary>
    Task<PaymentInstruction?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// The status of the annuity's live instruction (any status except Failed or Cancelled), or null if it has none.
    /// Checked by <c>CreateInstructionFromInboxHandler</c>: a second activation is rejected with a clear reason, or
    /// waits if the live one is being cancelled (CancelRequested), because that is a correction in progress.
    /// </summary>
    /// <remarks>
    /// The unique index <c>UX_PaymentInstruction_ActivePerAnnuity</c> enforces the same rule in the database, in case
    /// two creators pass this check at the same moment.
    /// </remarks>
    Task<PaymentInstructionStatus?> GetActiveInstructionStatusAsync(string annuityId, CancellationToken cancellationToken);

    /// <summary>Locks due Pending rows (UPDLOCK, READPAST). Must be called inside a unit-of-work transaction.</summary>
    /// <remarks>
    /// Used by <c>SubmitDueInstructionsHandler</c> to claim a batch. UPDLOCK: "I'm going to change these"; READPAST:
    /// another worker skips rows already locked instead of waiting. So two copies of the service never claim the
    /// same instruction.
    /// </remarks>
    Task<IReadOnlyList<PaymentInstruction>> LockDueForSubmissionAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken);

    /// <summary>Locks due Unknown rows and Submitting rows whose lease has expired. Must be called inside a transaction.</summary>
    /// <remarks>Used by <c>ReconcileInstructionsHandler</c> to claim a batch, with the same locking as submission.</remarks>
    Task<IReadOnlyList<PaymentInstruction>> LockDueForReconciliationAsync(int batchSize, DateTime nowUtc, CancellationToken cancellationToken);
}
