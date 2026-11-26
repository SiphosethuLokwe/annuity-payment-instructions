using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Infrastructure.Persistence.Context;
using Testcontainers.MsSql;

namespace PaymentInstructions.IntegrationTests.Support;

public sealed class SqlServerContainerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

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

[CollectionDefinition(Name)]
public sealed class EndToEndTestGroup : ICollectionFixture<SqlServerContainerFixture>
{
    public const string Name = "End to end";
}
