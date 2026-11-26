using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Infrastructure.Persistence.Context;
using Testcontainers.MsSql;

namespace PaymentInstructions.IntegrationTests.Support;

/// <summary>One SQL Server container per test run; every test gets its own freshly migrated database.</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public async Task InitializeAsync() => await _container.StartAsync();

    public async Task DisposeAsync() => await _container.DisposeAsync();

    public async Task<string> CreateDatabaseAsync()
    {
        SqlConnectionStringBuilder builder = new(_container.GetConnectionString())
        {
            InitialCatalog = $"PaymentInstructions_{Guid.NewGuid():N}",
            TrustServerCertificate = true,
        };

        await using PaymentInstructionsDbContext db = CreateContext(builder.ConnectionString);
        await db.Database.MigrateAsync();
        return builder.ConnectionString;
    }

    public static PaymentInstructionsDbContext CreateContext(string connectionString) =>
        new(
            new DbContextOptionsBuilder<PaymentInstructionsDbContext>().UseSqlServer(connectionString).Options,
            Microsoft.Extensions.Options.Options.Create(new KafkaTopicOptions()));
}

[CollectionDefinition(Name)]
public sealed class SqlServerTestGroup : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
