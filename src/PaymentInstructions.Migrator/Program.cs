using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Vault.Extensions;
using PaymentInstructions.Migrator;

// One-off job: apply EF Core migrations with the migration login, then make sure the application's
// least-privilege login exists (read/write data and use the reference sequence; no schema changes).
// appsettings.json sits next to the binary; don't depend on the folder it was started from (dotnet run, Visual Studio, container).
HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = args, ContentRootPath = AppContext.BaseDirectory });
await builder.Configuration.ResolveVaultReferencesAsync();

using IHost host = builder.Build();
ILogger logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Migrator");
MigratorOptions options = builder.Configuration.GetSection(MigratorOptions.SectionName).Get<MigratorOptions>()
    ?? throw new InvalidOperationException($"Section {MigratorOptions.SectionName} is missing.");

string connectionString = builder.Configuration.GetConnectionString(MigratorOptions.ConnectionStringName)
    ?? throw new InvalidOperationException($"ConnectionStrings:{MigratorOptions.ConnectionStringName} is not set.");

await using (PaymentInstructionsDbContext db = new(
    new DbContextOptionsBuilder<PaymentInstructionsDbContext>().UseSqlServer(connectionString).Options,
    Microsoft.Extensions.Options.Options.Create(new KafkaTopicOptions())))
{
    IEnumerable<string> pending = await db.Database.GetPendingMigrationsAsync();
    logger.LogInformation("Applying migrations: {Migrations}", string.Join(", ", pending));
    await db.Database.MigrateAsync();
}

await using (SqlConnection connection = new(connectionString))
{
    await connection.OpenAsync();
    await using SqlCommand command = new(AppLoginSql.EnsureAppLogin, connection);
    command.Parameters.Add(new SqlParameter("@login", System.Data.SqlDbType.NVarChar, 128) { Value = options.AppLoginName });
    command.Parameters.Add(new SqlParameter("@password", System.Data.SqlDbType.NVarChar, 128) { Value = options.AppLoginPassword });
    await command.ExecuteNonQueryAsync();
}

logger.LogInformation("Database ready; application login {Login} has data read/write only", options.AppLoginName);
