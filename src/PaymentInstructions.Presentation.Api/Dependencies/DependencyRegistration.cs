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

internal static class DependencyRegistration
{
    /// <summary>Wires the projects together; each project registers its own services.</summary>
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
