using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.UnitOfWork;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;

namespace PaymentInstructions.UnitTests.Fakes;

/// <summary>Collects what a real save would turn into audit rows and outbox events.</summary>
internal sealed class FakeUnitOfWork(FakePaymentInstructionRepository instructions, FakeInboxRepository inbox) : IPaymentInstructionsUnitOfWork
{
    public List<(string Reference, StatusTransition Transition)> SavedTransitions { get; } = [];

    public List<(string Reference, StatusCheck Check)> SavedChecks { get; } = [];

    public int SaveCount { get; private set; }

    public int DiscardCount { get; private set; }

    public int TransactionCount { get; private set; }

    public Exception? FailNextSaveWith { get; set; }

    /// <summary>Fails the save with this 1-based number (counting every attempted save).</summary>
    public int? FailSaveNumber { get; set; }

    private int _attemptedSaves;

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

    public List<RejectedInboxMessage> SavedRejections { get; } = [];

    public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        TransactionCount++;
        return work(cancellationToken);
    }

    public void DiscardChanges()
    {
        inbox.DiscardPending();
        DiscardCount++;
    }
}
