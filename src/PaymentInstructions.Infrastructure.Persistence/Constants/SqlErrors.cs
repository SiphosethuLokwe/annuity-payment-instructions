using Microsoft.Data.SqlClient;

namespace PaymentInstructions.Infrastructure.Persistence.Constants;

internal static class SqlErrors
{
    /// <summary>Cannot insert duplicate key row in object with unique index.</summary>
    public const int UniqueIndexViolation = 2601;

    /// <summary>Violation of PRIMARY KEY or UNIQUE constraint.</summary>
    public const int UniqueConstraintViolation = 2627;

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
