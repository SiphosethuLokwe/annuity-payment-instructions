namespace PaymentInstructions.Domain.UnitOfWork.Exceptions;

/// <summary>Another worker changed the row first: its row version no longer matches.</summary>
public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
