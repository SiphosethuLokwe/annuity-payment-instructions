using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Infrastructure.Persistence.Context;
using Testcontainers.MsSql;

namespace PaymentInstructions.IntegrationTests.Support;

/// <summary>
/// Starts one real SQL Server 2022 in Docker (Testcontainers) for the end-to-end tests and gives each test its own
/// freshly migrated database.
/// </summary>
/// <remarks>
/// A real SQL Server, not an in-memory fake, because what is being tested depends on it: row locks (<c>UPDLOCK,
/// READPAST</c>), row versions, filtered unique indexes and <c>sp_getapplock</c> don't exist in EF's in-memory
/// provider.
/// </remarks>
public sealed class SqlServerContainerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>
    /// Creates a database with a random name, applies every migration, and returns its connection string. A database
    /// per test means tests can't see each other's rows.
    /// </summary>
    public async Task<string> CreateDatabaseAsync()
    {
        SqlConnectionStringBuilder builder = new(_container.GetConnectionString())
        {
            InitialCatalog = $"E2E_{Guid.NewGuid():N}",
            TrustServerCertificate = true,
        };

        await using PaymentInstructionsDbContext db = new(
            new DbContextOptionsBuilder<PaymentInstructionsDbContext>().UseSqlServer(builder.ConnectionString).Options,
            Microsoft.Extensions.Options.Options.Create(new KafkaTopicOptions()));
        await db.Database.MigrateAsync();
        return builder.ConnectionString;
    }
}

/// <summary>
/// The xUnit collection that shares one <see cref="SqlServerContainerFixture"/> across all end-to-end tests, so the
/// container starts once.
/// </summary>
[CollectionDefinition(Name)]
public sealed class EndToEndTestGroup : ICollectionFixture<SqlServerContainerFixture>
{
    public const string Name = "End to end";
}
