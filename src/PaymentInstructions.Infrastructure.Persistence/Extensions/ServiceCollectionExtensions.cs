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

    /// <summary>The DbContext, repositories, unit of work and the database health check.</summary>
    /// <remarks>
    /// Called by <c>DependencyRegistration.AddPaymentInstructionServices</c> in the API. Everything is scoped: one
    /// DbContext per request or per worker iteration, so each job run starts with an empty change tracker. Fails at
    /// startup if the connection string is missing, rather than on the first query. The health check is tagged
    /// "ready", so the service reports not-ready while the database is unreachable.
    /// </remarks>
    public static IServiceCollection AddPersistence(this IServiceCollection services)
    {
        services.AddDbContext<PaymentInstructionsDbContext>((provider, options) =>
        {
            string? connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException($"ConnectionStrings:{ConnectionStringName} is not set.");
            }

            options.UseSqlServer(connectionString);
        });

        services.AddScoped<IPaymentInstructionsUnitOfWork, PaymentInstructionsUnitOfWork>();
        services.AddScoped<IInboxRepository, InboxRepository>();
        services.AddScoped<IPaymentInstructionRepository, PaymentInstructionRepository>();
        services.AddScoped<IReferenceGenerator, ReferenceGenerator>();
        services.AddScoped<IOutboxStore, OutboxStore>();
        services.AddScoped<IArchiveStore, ArchiveStore>();
        services.AddScoped<IPaymentInstructionReadStore, PaymentInstructionReadStore>();

        services.AddHealthChecks().AddDbContextCheck<PaymentInstructionsDbContext>(DatabaseHealthCheck, tags: [HealthCheckTags.Ready]);

        return services;
    }
}
