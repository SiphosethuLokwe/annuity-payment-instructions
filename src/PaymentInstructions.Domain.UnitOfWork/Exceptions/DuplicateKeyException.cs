namespace PaymentInstructions.Domain.UnitOfWork.Exceptions;

/// <summary>A unique index refused the save: the row (event, Kafka position, active instruction ...) already exists.</summary>
public sealed class DuplicateKeyException : Exception
{
    public DuplicateKeyException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
