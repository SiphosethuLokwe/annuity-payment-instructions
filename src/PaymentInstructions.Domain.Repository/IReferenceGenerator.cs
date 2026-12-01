namespace PaymentInstructions.Domain.Repository;

/// <summary>Hands out our payment references (P-10001, P-10002...).</summary>
/// <remarks>
/// Used by <c>CreateInstructionFromInboxHandler</c>; implemented by <c>ReferenceGenerator</c> with a SQL Server
/// sequence, so references never repeat even with several copies of the service. Numbers skipped by a failed save
/// are simply never used, which is fine for an idempotency key.
/// </remarks>
public interface IReferenceGenerator
{
    /// <summary>Returns the next unique payment reference, for example P-10001.</summary>
    Task<string> NextAsync(CancellationToken cancellationToken);
}
