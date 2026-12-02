namespace PaymentInstructions.Migrator;

/// <summary>Settings for the Migrator, read from the <c>Migrator</c> section (the password is resolved from Vault).</summary>
internal sealed record MigratorOptions
{
    public const string SectionName = "Migrator";

    /// <summary>The connection string for the migration login (allowed to change the schema), not the application's.</summary>
    public const string ConnectionStringName = "Migrations";

    /// <summary>The application's least-privilege login, created or updated by <c>AppLoginSql</c>.</summary>
    public required string AppLoginName { get; init; }

    /// <summary>That login's password. Set again on every run, so rotating it in Vault and re-running the Migrator is enough.</summary>
    public required string AppLoginPassword { get; init; }
}
