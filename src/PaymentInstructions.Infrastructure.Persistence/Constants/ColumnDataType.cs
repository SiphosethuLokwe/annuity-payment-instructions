namespace PaymentInstructions.Infrastructure.Persistence.Constants;

/// <summary>
/// The SQL Server column types used in the EF mappings, in one place, so every table uses the same type for the
/// same kind of value (no magic strings in the mappings).
/// </summary>
internal static class ColumnDataType
{
    public const string BigInt = "bigint";
    public const string Int = "int";
    public const string TinyInt = "tinyint";
    public const string UniqueIdentifier = "uniqueidentifier";
    public const string DateTime2 = "datetime2(7)";
    public const string Decimal18Scale2 = "decimal(18,2)";
    public const string Char3 = "char(3)";
    public const string Varchar10 = "varchar(10)";
    public const string Varchar20 = "varchar(20)";
    public const string Varchar32 = "varchar(32)";
    public const string Varchar50 = "varchar(50)";
    /// <summary>Exactly fits a W3C <c>traceparent</c> header (55 characters).</summary>
    public const string Varchar55 = "varchar(55)";
    public const string Varchar100 = "varchar(100)";
    public const string Varchar200 = "varchar(200)";
    public const string Nvarchar300 = "nvarchar(300)";
    public const string Nvarchar500 = "nvarchar(500)";
    public const string NvarcharMax = "nvarchar(max)";
    /// <summary>
    /// SQL Server changes this value automatically on every update of the row. EF uses it for optimistic
    /// concurrency: a save fails if the row changed since it was read.
    /// </summary>
    public const string RowVersion = "rowversion";
}
