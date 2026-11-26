using PaymentInstructions.Domain.Models.Queries;

namespace PaymentInstructions.Domain.Repository;

/// <summary>Read side for the status API and the status gauges. Projects straight to views; never returns entities.</summary>
public interface IPaymentInstructionReadStore
{
    Task<PaymentInstructionView?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<PaymentInstructionView>> ListByAnnuityAsync(string annuityId, int maxResults, CancellationToken cancellationToken);

    Task<IReadOnlyList<StatusHistoryEntry>?> GetHistoryAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<StatusCount>> CountByStatusAsync(CancellationToken cancellationToken);

    Task<DateTime?> GetOldestUnknownSinceAsync(CancellationToken cancellationToken);
}
