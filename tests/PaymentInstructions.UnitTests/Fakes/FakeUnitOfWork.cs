using Moq;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Domain.UnitOfWork;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;

namespace PaymentInstructions.UnitTests.Fakes;

/// <summary>
/// Collects what a real save would turn into audit rows and outbox events. It is also its own factory, so a handler's
/// every run gets this same object and the test can look at it afterwards.
/// </summary>
internal sealed class FakeUnitOfWork(FakePaymentInstructionRepository instructions, FakeInboxRepository inbox)
    : IPaymentInstructionsUnitOfWork, IUnitOfWorkFactory<IPaymentInstructionsUnitOfWork>
{
    public IInboxRepository InboxRepository => inbox;

    public IPaymentInstructionRepository PaymentInstructionRepository => instructions;

    public IReferenceGenerator ReferenceGenerator { get; set; } = new SequenceReferenceGenerator();

    public IOutboxStore OutboxStore { get; set; } = new Mock<IOutboxStore>().Object;

    public IArchiveStore ArchiveStore { get; set; } = new Mock<IArchiveStore>().Object;

    /// <summary>How many units of work the handler created.</summary>
    public int CreateCount { get; private set; }

    /// <summary>How many units of work the handler disposed; should equal <see cref="CreateCount"/>.</summary>
    public int DisposeCount { get; private set; }

    public IPaymentInstructionsUnitOfWork Create()
    {
        CreateCount++;
        return this;
    }

    public void Dispose() => DisposeCount++;

    /// <summary>
    /// Every status change that was saved: what the real save would write as audit rows and outbox events.
    /// </summary>
    public List<(string Reference, StatusTransition Transition)> SavedTransitions { get; } = [];

    /// <summary>
    /// Every inconclusive status check that was saved.
    /// </summary>
    public List<(string Reference, StatusCheck Check)> SavedChecks { get; } = [];

    /// <summary>
    /// Successful saves.
    /// </summary>
    public int SaveCount { get; private set; }

    /// <summary>
    /// How many times the handler threw away its changes after a failure.
    /// </summary>
    public int DiscardCount { get; private set; }

    /// <summary>
    /// How many times work ran inside a transaction (the claims).
    /// </summary>
    public int TransactionCount { get; private set; }

    /// <summary>
    /// Makes the next save throw this exception once.
    /// </summary>
    public Exception? FailNextSaveWith { get; set; }

    /// <summary>Fails the save with this 1-based number (counting every attempted save).</summary>
    public int? FailSaveNumber { get; set; }

    private int _attemptedSaves;

    /// <summary>
    /// Fails if a failure was set up; otherwise commits the staged inbox changes and moves the recorded transitions,
    /// checks and rejections into the "saved" lists, clearing them on the entities just as the real DbContext does.
    /// </summary>
    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        _attemptedSaves++;
        if (FailNextSaveWith is { } failure)
        {
            FailNextSaveWith = null;
            throw failure;
        }

        if (FailSaveNumber == _attemptedSaves)
        {
            throw new ConcurrencyConflictException("row version changed");
        }

        inbox.CommitPending();
        SaveCount++;
        foreach (PaymentInstruction instruction in instructions.Instructions)
        {
            SavedTransitions.AddRange(instruction.RecordedTransitions.Select(t => (instruction.Reference, t)));
            SavedChecks.AddRange(instruction.RecordedChecks.Select(c => (instruction.Reference, c)));
            instruction.ClearRecordedTransitions();
            instruction.ClearRecordedChecks();
        }

        SavedRejections.AddRange(inbox.NewlyRejected);
        inbox.NewlyRejected.Clear();

        return Task.CompletedTask;
    }

    /// <summary>
    /// Rejections that were saved; the real save writes a rejection event for each.
    /// </summary>
    public List<RejectedInboxMessage> SavedRejections { get; } = [];

    /// <summary>
    /// Counts the transaction and runs the work; no real transaction.
    /// </summary>
    public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        TransactionCount++;
        return work(cancellationToken);
    }

    /// <summary>
    /// Throws away staged inbox changes and counts the discard.
    /// </summary>
    public void DiscardChanges()
    {
        inbox.DiscardPending();
        DiscardCount++;
    }
}
