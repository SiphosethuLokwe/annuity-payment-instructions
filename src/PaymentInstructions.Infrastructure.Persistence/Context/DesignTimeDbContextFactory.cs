using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PaymentInstructions.Application.Models.Configuration;

namespace PaymentInstructions.Infrastructure.Persistence.Context;

/// <summary>Lets `dotnet ef migrations add` build the model without starting the app. Never connects.</summary>
/// <remarks>
/// Without it, the EF tools would try to start the whole API (Vault, Kafka, Keycloak settings) just to read the
/// model. The connection string is a dummy; the empty Kafka options are fine because no event is ever written here.
/// </remarks>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<PaymentInstructionsDbContext>
{
    /// <summary>Called by the <c>dotnet ef</c> tools, never by the running application.</summary>
    public PaymentInstructionsDbContext CreateDbContext(string[] args)
    {
        DbContextOptions<PaymentInstructionsDbContext> options = new DbContextOptionsBuilder<PaymentInstructionsDbContext>()
            .UseSqlServer("Server=design-time-only;Database=PaymentInstructions;Integrated Security=false")
            .Options;
        return new PaymentInstructionsDbContext(options, Microsoft.Extensions.Options.Options.Create(new KafkaTopicOptions()));
    }
}
