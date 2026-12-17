using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Authentication.Clients;
using PaymentInstructions.Application.Authentication.Constants;
using PaymentInstructions.Application.Authentication.Interfaces;
using PaymentInstructions.Application.HttpService.Extensions;
using PaymentInstructions.Application.Models.Configuration;

namespace PaymentInstructions.Application.Authentication.Extensions;

/// <summary>Registers the outgoing authentication client with dependency injection.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>The cached client credentials token and its resilient HTTP client.</summary>
    /// <remarks>
    /// Called at startup by <c>DependencyRegistration</c> (Presentation.Api). The options are validated on start, so a
    /// missing token endpoint or client id stops the app straight away instead of failing on the first payment.
    /// </remarks>
    public static IServiceCollection AddAuthenticationClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OAuthClientOptions>().Bind(configuration.GetSection(OAuthClientOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();

        return services
            .AddSingleton<IAuthenticationClient, AuthenticationClient>()
            .AddResilientHttpClient(AuthenticationClientConstants.HttpClientName, (provider, options) =>
                options.Timeout = provider.GetRequiredService<IOptions<OAuthClientOptions>>().Value.Timeout);
    }
}
