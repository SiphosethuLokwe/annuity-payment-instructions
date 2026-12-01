using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities;

/// <summary>Append-only: one row per status change, written in the same transaction as the change.</summary>
/// <remarks>
/// Created by <c>PaymentInstructionsDbContext.SaveChangesAsync</c> from each <see cref="StatusTransition"/> the
/// instruction recorded. Read by the history API (<c>GET /api/v1/payment-instructions/{id}/history</c>). It answers
/// "what happened to P-12345, when, why and who did it". A unique index on (instruction, version) stops the same
/// change being written twice.
/// </remarks>
public sealed class PaymentInstructionAudit
{
    public long Id { get; init; }

    public required Guid PaymentInstructionId { get; init; }

    /// <summary>Null on the first row, when the instruction was created.</summary>
    public required PaymentInstructionStatus? FromStatus { get; init; }

    public required PaymentInstructionStatus ToStatus { get; init; }

    /// <summary>1 for the first status, then +1 for each change. Puts the history in order.</summary>
    public required int StatusVersion { get; init; }

    /// <summary>Why it changed, in words (for example "Outcome unknown, status check scheduled: TIMEOUT"). Cut to 300 characters.</summary>
    public required string Reason { get; init; }

    /// <summary>Who made the change: a worker name (see <c>WorkerNames</c>) or the operator's name.</summary>
    public required string Actor { get; init; }

    /// <summary>The OpenTelemetry trace id at the time, so you can jump from this row to the trace in the tracing tool.</summary>
    public required string? TraceId { get; init; }

    public required DateTime OccurredAtUtc { get; init; }
}
