using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Application.Authentication.Clients;
using PaymentInstructions.Application.Authentication.Handlers;
using PaymentInstructions.Application.Authentication.Interfaces;
using PaymentInstructions.Application.Models.Configuration;

namespace PaymentInstructions.Application.Authentication.Extensions;

/// <summary>Registers the outgoing authentication pieces with dependency injection.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>OAuth2 client credentials: a cached access token and the handler that adds it to outgoing calls.</summary>
    /// <remarks>
    /// Called at startup by <c>DependencyRegistration</c> (Presentation.Api). The options are validated on start, so a missing token endpoint or client id
    /// stops the app straight away instead of failing on the first payment. <c>DependencyRegistration</c> then adds
    /// <see cref="BearerTokenHandler"/> to the Payment Service client's pipeline.
    /// </remarks>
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
