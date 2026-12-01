using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.Domain.Repository;

namespace PaymentInstructions.IntegrationTests.Support;

/// <summary>
/// A hard-coded read store for the status API tests: one known instruction (P-12345, Succeeded) and nothing else.
/// </summary>
/// <remarks>
/// Lets the API tests check routing, security and response shapes without a database.
/// </remarks>
internal sealed class FakeReadStore : IPaymentInstructionReadStore
{
    /// <summary>
    /// The only id this store knows; any other id behaves as "not found".
    /// </summary>
    public static readonly Guid KnownId = Guid.Parse("0195a1b2-0000-7000-8000-000000012345");

    public Task<PaymentInstructionView?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(id == KnownId ? View() : null);

    public Task<IReadOnlyList<PaymentInstructionView>> ListByAnnuityAsync(string annuityId, int maxResults, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PaymentInstructionView>>(annuityId == "ANN-100245" ? [View()] : []);

    public Task<IReadOnlyList<StatusHistoryEntry>?> GetHistoryAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StatusHistoryEntry>?>(id == KnownId
            ? [new StatusHistoryEntry { FromStatus = null, ToStatus = "Pending", StatusVersion = 1, Reason = "Created", Actor = "instruction-creator", TraceId = null, OccurredAtUtc = DateTime.UtcNow }]
            : null);

    public Task<IReadOnlyList<StatusCount>> CountByStatusAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StatusCount>>([]);

    public Task<DateTime?> GetOldestUnknownSinceAsync(CancellationToken cancellationToken) => Task.FromResult<DateTime?>(null);

    /// <summary>
    /// The view returned for the known instruction.
    /// </summary>
    private static PaymentInstructionView View() => new()
    {
        Id = KnownId,
        Reference = "P-12345",
        AnnuityId = "ANN-100245",
        Status = "Succeeded",
        StatusVersion = 4,
        Amount = 18500.00m,
        Currency = "ZAR",
        Frequency = "MONTHLY",
        PaymentDay = 25,
        SubmissionAttempts = 1,
        ReconciliationAttempts = 0,
        ExternalPaymentId = "PAY-889",
        LastErrorCode = null,
        CreatedAtUtc = DateTime.UtcNow,
        UpdatedAtUtc = DateTime.UtcNow,
    };
}
