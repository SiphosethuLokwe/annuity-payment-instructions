using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Prometheus;
using PaymentInstructions.Application.Abstractions;
using PaymentInstructions.Application.Queries;
using PaymentInstructions.Infrastructure.Eligibility;
using PaymentInstructions.Infrastructure.Messaging;
using PaymentInstructions.Infrastructure.Observability;
using PaymentInstructions.Infrastructure.PaymentService;
using PaymentInstructions.Infrastructure.Persistence;
using PaymentInstructions.Infrastructure.Persistence.Repositories;
using PaymentInstructions.Infrastructure.Security;

namespace PaymentInstructions.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "PaymentInstructions";
    public const string DatabaseHealthCheck = "database";
    public const string KafkaHealthCheckName = "kafka";
    public const string ReadyTag = "ready";
    private const string TokenHttpClient = "oauth-token";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PaymentServiceOptions>().Bind(configuration.GetSection(PaymentServiceOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<OAuthClientOptions>().Bind(configuration.GetSection(OAuthClientOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<KafkaOptions>().Bind(configuration.GetSection(KafkaOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<EligibilityStubOptions>().Bind(configuration.GetSection(EligibilityStubOptions.SectionName));

        services.AddDbContext<PaymentInstructionsDbContext>((provider, options) =>
        {
            string? connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException($"ConnectionStrings:{ConnectionStringName} is not set.");
            }

            options.UseSqlServer(connectionString);
        });
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IInboxRepository, InboxRepository>();
        services.AddScoped<IPaymentInstructionRepository, PaymentInstructionRepository>();
        services.AddScoped<IReferenceGenerator, ReferenceGenerator>();
        services.AddScoped<IOutboxStore, OutboxStore>();
        services.AddScoped<IArchiveStore, ArchiveStore>();
        services.AddScoped<IPaymentInstructionReadStore, PaymentInstructionReadStore>();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IRandomSource, SystemRandomSource>();
        services.AddSingleton<IMetricFactory>(_ => Metrics.WithCustomRegistry(Metrics.DefaultRegistry));
        services.AddSingleton<IPaymentInstructionMetrics, PrometheusPaymentInstructionMetrics>();
        services.AddSingleton<IAnnuityEligibilityService, StubAnnuityEligibilityService>();

        services.AddSingleton<KafkaClientConfigFactory>();
        services.AddSingleton<IEventPublisher, KafkaEventPublisher>();

        services.AddHttpClient(TokenHttpClient);
        services.AddSingleton<ITokenProvider>(provider => new ClientCredentialsTokenProvider(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(TokenHttpClient),
            provider.GetRequiredService<IOptions<OAuthClientOptions>>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<ClientCredentialsTokenProvider>>()));
        services.AddTransient<BearerTokenHandler>();
        services.AddPaymentServiceHttpClient().AddHttpMessageHandler<BearerTokenHandler>();

        services.AddHealthChecks()
            .AddDbContextCheck<PaymentInstructionsDbContext>(DatabaseHealthCheck, tags: [ReadyTag])
            .AddCheck<KafkaHealthCheck>(KafkaHealthCheckName, tags: [ReadyTag]);

        return services;
    }
}
