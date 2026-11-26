namespace PaymentInstructions.Domain.UnitOfWork.Exceptions;

/// <summary>Another worker changed the row first (row version) or a unique index refused the change.</summary>
public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
