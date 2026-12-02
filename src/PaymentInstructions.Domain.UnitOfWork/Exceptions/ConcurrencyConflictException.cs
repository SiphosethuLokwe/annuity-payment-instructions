namespace PaymentInstructions.Domain.UnitOfWork.Exceptions;

/// <summary>Another worker changed the row first: its row version no longer matches.</summary>
/// <remarks>
/// Thrown by <c>PaymentInstructionsDbContext.SaveChangesAsync</c> in place of EF Core's
/// <c>DbUpdateConcurrencyException</c>, so the Application layer doesn't depend on EF Core. The submit job uses it to
/// detect that reconciliation took over (it then doesn't send); the review API returns 409.
/// </remarks>
public sealed class ConcurrencyConflictException : Exception
{
    /// <summary>Creates the exception, keeping EF Core's original error as the inner exception.</summary>
    public ConcurrencyConflictException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
