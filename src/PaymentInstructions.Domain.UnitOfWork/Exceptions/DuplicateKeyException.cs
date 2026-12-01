namespace PaymentInstructions.Domain.UnitOfWork.Exceptions;

/// <summary>A unique index refused the save: the row (event, Kafka position, active instruction ...) already exists.</summary>
/// <remarks>
/// Thrown by <c>PaymentInstructionsDbContext.SaveChangesAsync</c> when SQL Server reports a unique index violation, in
/// place of EF Core's <c>DbUpdateException</c>. <c>AnnuityActivatedHandler</c> catches it to treat a redelivered
/// Kafka message as "already received".
/// </remarks>
public sealed class DuplicateKeyException : Exception
{
    /// <summary>Creates the exception, keeping the database error as the inner exception.</summary>
    public DuplicateKeyException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
