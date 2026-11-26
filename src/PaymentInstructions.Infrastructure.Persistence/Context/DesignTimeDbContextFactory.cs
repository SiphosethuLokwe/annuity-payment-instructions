using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PaymentInstructions.Application.Models.Configuration;

namespace PaymentInstructions.Infrastructure.Persistence.Context;

/// <summary>Lets `dotnet ef migrations add` build the model without starting the app. Never connects.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<PaymentInstructionsDbContext>
{
    public PaymentInstructionsDbContext CreateDbContext(string[] args)
    {
        DbContextOptions<PaymentInstructionsDbContext> options = new DbContextOptionsBuilder<PaymentInstructionsDbContext>()
            .UseSqlServer("Server=design-time-only;Database=PaymentInstructions;Integrated Security=false")
            .Options;
        return new PaymentInstructionsDbContext(options, Microsoft.Extensions.Options.Options.Create(new KafkaTopicOptions()));
    }
}
