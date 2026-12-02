using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Repositories;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.Infrastructure.Persistence.Repositories;

/// <summary>
/// Tests that references come from the SQL Server sequence: P-12345 first, then one higher each time, never repeated.
/// </summary>
[Collection(SqlServerTestGroup.Name)]
public sealed class ReferenceGeneratorTests(SqlServerFixture sql)
{
    [Fact]
    public async Task NextAsync_FreshDatabase_StartsAtP12345AndIncrements()
    {
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(await sql.CreateDatabaseAsync());
        ReferenceGenerator generator = new(db);

        string first = await generator.NextAsync(CancellationToken.None);
        string second = await generator.NextAsync(CancellationToken.None);

        Assert.Equal("P-12345", first);
        Assert.Equal("P-12346", second);
    }
}
