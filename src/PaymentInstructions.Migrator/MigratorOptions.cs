namespace PaymentInstructions.Migrator;

internal sealed record MigratorOptions
{
    public const string SectionName = "Migrator";
    public const string ConnectionStringName = "Migrations";

    public required string AppLoginName { get; init; }

    public required string AppLoginPassword { get; init; }
}
