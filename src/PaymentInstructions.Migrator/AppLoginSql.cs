namespace PaymentInstructions.Migrator;

/// <summary>
/// The SQL that creates (or updates) the application's own database login, with only the rights it needs:
/// read and write data, and take numbers from the reference sequence. It cannot create, alter or drop tables.
/// </summary>
/// <remarks>Run by the Migrator's <c>Program</c> after the migrations, using the more powerful migration login.</remarks>
internal static class AppLoginSql
{
    // Login name and password arrive as parameters; QUOTENAME quotes them inside the dynamic DDL,
    // because CREATE LOGIN cannot take parameters directly. Idempotent: safe to run on every start.
    public const string EnsureAppLogin = @"
DECLARE @sql nvarchar(max);

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = @login)
    SET @sql = N'CREATE LOGIN ' + QUOTENAME(@login) + N' WITH PASSWORD = ' + QUOTENAME(@password, '''') + N', CHECK_POLICY = OFF;';
ELSE
    SET @sql = N'ALTER LOGIN ' + QUOTENAME(@login) + N' WITH PASSWORD = ' + QUOTENAME(@password, '''') + N';';
EXEC sp_executesql @sql;

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @login)
BEGIN
    SET @sql = N'CREATE USER ' + QUOTENAME(@login) + N' FOR LOGIN ' + QUOTENAME(@login) + N';';
    EXEC sp_executesql @sql;
END

SET @sql = N'ALTER ROLE db_datareader ADD MEMBER ' + QUOTENAME(@login) + N';'
    + N'ALTER ROLE db_datawriter ADD MEMBER ' + QUOTENAME(@login) + N';'
    + N'GRANT UPDATE ON OBJECT::[dbo].[PaymentReferenceSequence] TO ' + QUOTENAME(@login) + N';';
EXEC sp_executesql @sql;";
}
