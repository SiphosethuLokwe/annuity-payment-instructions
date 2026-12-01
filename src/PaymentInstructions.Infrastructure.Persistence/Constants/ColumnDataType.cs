namespace PaymentInstructions.Infrastructure.Persistence.Constants;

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
    public const string Varchar55 = "varchar(55)";
    public const string Varchar100 = "varchar(100)";
    public const string Varchar200 = "varchar(200)";
    public const string Nvarchar300 = "nvarchar(300)";
    public const string Nvarchar500 = "nvarchar(500)";
    public const string NvarcharMax = "nvarchar(max)";
    public const string RowVersion = "rowversion";
}
