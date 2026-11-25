using PaymentInstructions.Application.Abstractions;
using PaymentInstructions.Domain.PaymentInstructions;

namespace PaymentInstructions.Application.Tests.Fakes;

/// <summary>Collects what a real save would turn into audit rows and outbox events.</summary>
internal sealed class FakeUnitOfWork(FakePaymentInstructionRepository instructions, FakeInboxRepository inbox) : IUnitOfWork
{
    public List<(string Reference, StatusTransition Transition)> SavedTransitions { get; } = [];

    public int SaveCount { get; private set; }

    public int DiscardCount { get; private set; }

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

        SaveCount++;
        foreach (PaymentInstruction instruction in instructions.Instructions)
        {
            SavedTransitions.AddRange(instruction.RecordedTransitions.Select(t => (instruction.Reference, t)));
            instruction.ClearRecordedTransitions();
        }

        foreach (Domain.Inbox.InboxMessage message in inbox.Messages.Where(m => m.RecordedRejection is not null))
        {
            SavedRejections.Add(message.RecordedRejection!);
            message.ClearRecordedRejection();
        }

        return Task.CompletedTask;
    }

    public List<Domain.Inbox.InboxRejection> SavedRejections { get; } = [];

    public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) =>
        work(cancellationToken);

    public void DiscardChanges() => DiscardCount++;
}
