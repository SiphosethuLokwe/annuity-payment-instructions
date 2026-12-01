using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Thirdparty.EligibilityApi.Clients;
using PaymentInstructions.Domain.Interfaces;

namespace PaymentInstructions.Application.Thirdparty.EligibilityApi.Extensions;

/// <summary>Registers the annuity eligibility check with dependency injection.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>A stub of the policy administration system's eligibility check; a real client would replace it.</summary>
    /// <remarks>Registered as a singleton because the stub holds no per-request state.</remarks>
    public static IServiceCollection AddEligibilityApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EligibilityStubOptions>().Bind(configuration.GetSection(EligibilityStubOptions.SectionName));
        services.AddSingleton<IAnnuityEligibilityService, StubAnnuityEligibilityService>();
        return services;
    }
}
