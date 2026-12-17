using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Application.Constants;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Domain.UnitOfWork;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Repositories;
using PaymentInstructions.Infrastructure.Persistence.UnitOfWork;

namespace PaymentInstructions.Infrastructure.Persistence.Extensions;

/// <summary>Registers the persistence layer with dependency injection.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>The name under <c>ConnectionStrings</c> in configuration (the application's least-privilege login).</summary>
    public const string ConnectionStringName = "PaymentInstructions";

    /// <summary>The name of the database health check, reported on <c>/health/ready</c>.</summary>
    public const string DatabaseHealthCheck = "database";

    /// <summary>The DbContext factory, the unit of work factory, the read store and the database health check.</summary>
    /// <remarks>
    /// Called by <c>DependencyRegistration.AddPaymentInstructionServices</c> in the API. Handlers get
    /// <c>IUnitOfWorkFactory&lt;IPaymentInstructionsUnitOfWork&gt;</c> and create a unit of work (its own DbContext and
    /// repositories) per run, as in TFG. The read store, used only by the query endpoints and the status gauge, stays a
    /// scoped service on a scoped DbContext: reads need no transaction boundary. Fails at startup if the connection
    /// string is missing. The health check is tagged "ready", so the service reports not-ready while the database is
    /// unreachable.
    /// </remarks>
    public static IServiceCollection AddPersistence(this IServiceCollection services)
    {
        services.AddDbContextFactory<PaymentInstructionsDbContext>((provider, options) =>
        {
            string? connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException($"ConnectionStrings:{ConnectionStringName} is not set.");
            }

            options.UseSqlServer(connectionString);
        });

        services.AddScoped(provider => provider.GetRequiredService<IDbContextFactory<PaymentInstructionsDbContext>>().CreateDbContext());
        services.AddSingleton<IUnitOfWorkFactory<IPaymentInstructionsUnitOfWork>, PaymentInstructionsUnitOfWorkFactory>();
        services.AddScoped<IPaymentInstructionReadStore, PaymentInstructionReadStore>();

        services.AddHealthChecks().AddDbContextCheck<PaymentInstructionsDbContext>(DatabaseHealthCheck, tags: [HealthCheckTags.Ready]);

        return services;
    }
}
