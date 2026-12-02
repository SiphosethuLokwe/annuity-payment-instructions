using PaymentInstructions.Application.Authentication.Extensions;
using PaymentInstructions.Application.Authentication.Handlers;
using PaymentInstructions.Application.BackgroundJobs.Extensions;
using PaymentInstructions.Application.Helpers;
using PaymentInstructions.Application.Service.Extensions;
using PaymentInstructions.Application.Thirdparty.EligibilityApi.Extensions;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Extensions;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Infrastructure.Kafka.Extensions;
using PaymentInstructions.Infrastructure.Observability.Extensions;
using PaymentInstructions.Infrastructure.Persistence.Extensions;

namespace PaymentInstructions.Presentation.Api.Dependencies;

/// <summary>The composition root: the one place the API wires every project together.</summary>
internal static class DependencyRegistration
{
    /// <summary>Wires the projects together; each project registers its own services.</summary>
    /// <remarks>
    /// Called by <c>Program.BuildAsync</c>. <c>TimeProvider</c> and <c>IRandomSource</c> are registered here so tests
    /// can swap in a fake clock and fixed randomness. <c>BearerTokenHandler</c> is added to the Payment Service
    /// HttpClient, so every call to it carries our Keycloak token.
    /// </remarks>
    public static IServiceCollection AddPaymentInstructionServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IRandomSource, SystemRandomSource>();

        services.AddApplicationServices(configuration);
        services.AddBackgroundJobs(configuration);
        services.AddAuthenticationClient(configuration);
        services.AddPaymentApi(configuration).AddHttpMessageHandler<BearerTokenHandler>();
        services.AddEligibilityApi(configuration);
        services.AddPersistence();
        services.AddKafka(configuration);
        services.AddPrometheusMetrics();

        return services;
    }
}
