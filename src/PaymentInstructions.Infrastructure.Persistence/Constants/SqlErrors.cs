using Microsoft.Data.SqlClient;

namespace PaymentInstructions.Infrastructure.Persistence.Constants;

/// <summary>SQL Server error numbers the code reacts to, and a helper to recognise them.</summary>
internal static class SqlErrors
{
    /// <summary>Cannot insert duplicate key row in object with unique index.</summary>
    public const int UniqueIndexViolation = 2601;

    /// <summary>Violation of PRIMARY KEY or UNIQUE constraint.</summary>
    public const int UniqueConstraintViolation = 2627;

    /// <summary>
    /// True if the exception, or any exception inside it, is a SQL Server "duplicate key" error (2601 or 2627).
    /// </summary>
    /// <remarks>
    /// Called by <c>PaymentInstructionsDbContext.SaveChangesAsync</c>, which turns the error into a
    /// <c>DuplicateKeyException</c>. The unique indexes are business rules (one instruction per event, one live
    /// instruction per annuity), so the handlers need to tell "a rule refused it" apart from any other database error.
    /// EF wraps the <c>SqlException</c> in a <c>DbUpdateException</c>, which is why it walks the inner exceptions.
    /// </remarks>
    public static bool IsUniqueViolation(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException sql && sql.Errors.Cast<SqlError>().Any(e => e.Number is UniqueIndexViolation or UniqueConstraintViolation))
            {
                return true;
            }
        }

        return false;
    }
}
