using PaymentInstructions.Domain.Models.Queries;

namespace PaymentInstructions.Domain.Repository;

/// <summary>Read side for the status API and the status gauges. Projects straight to views; never returns entities.</summary>
/// <remarks>
/// The read side of CQRS: queries here are read-only (no tracking, no locks) and are kept apart from
/// <see cref="IPaymentInstructionRepository"/>, which loads entities to change them. Implemented by
/// <c>PaymentInstructionReadStore</c>.
/// </remarks>
public interface IPaymentInstructionReadStore
{
    /// <summary>One instruction, or null if the id doesn't exist (the API returns 404). Used by <c>GET /api/v1/payment-instructions/{id}</c>.</summary>
    Task<PaymentInstructionView?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// The instructions for one annuity, newest first, at most <paramref name="maxResults"/>. Used by
    /// <c>GET /api/v1/payment-instructions?annuityId=...</c>.
    /// </summary>
    Task<IReadOnlyList<PaymentInstructionView>> ListByAnnuityAsync(string annuityId, int maxResults, CancellationToken cancellationToken);

    /// <summary>
    /// Every status change of one instruction, oldest first. Returns null if the instruction doesn't exist (404),
    /// which is different from an empty list. Used by <c>GET /api/v1/payment-instructions/{id}/history</c>.
    /// </summary>
    Task<IReadOnlyList<StatusHistoryEntry>?> GetHistoryAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>How many instructions are in each status, including 0 for empty ones. Used by <c>StatusGaugeWorker</c>.</summary>
    Task<IReadOnlyList<StatusCount>> CountByStatusAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The <c>UpdatedAtUtc</c> of the Unknown instruction that has gone longest without a change, or null if there are
    /// none. Used by <c>StatusGaugeWorker</c> for the oldest-Unknown metric.
    /// </summary>
    Task<DateTime?> GetOldestUnknownSinceAsync(CancellationToken cancellationToken);
}
