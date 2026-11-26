using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Application.Authentication.Clients;
using PaymentInstructions.Application.Authentication.Handlers;
using PaymentInstructions.Application.Authentication.Interfaces;
using PaymentInstructions.Application.Models.Configuration;

namespace PaymentInstructions.Application.Authentication.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>OAuth2 client credentials: a cached access token and the handler that adds it to outgoing calls.</summary>
    public static IServiceCollection AddAuthenticationClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OAuthClientOptions>().Bind(configuration.GetSection(OAuthClientOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();

        // The provider is a singleton (it holds the cached token); it asks the factory for a client per token request.
        services.AddHttpClient(ClientCredentialsTokenProvider.HttpClientName);
        services.AddSingleton<ITokenProvider, ClientCredentialsTokenProvider>();
        services.AddTransient<BearerTokenHandler>();

        return services;
    }
}
