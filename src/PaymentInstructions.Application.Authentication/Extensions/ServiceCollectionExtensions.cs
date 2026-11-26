using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Authentication.Clients;
using PaymentInstructions.Application.Authentication.Handlers;
using PaymentInstructions.Application.Authentication.Interfaces;
using PaymentInstructions.Application.Models.Configuration;

namespace PaymentInstructions.Application.Authentication.Extensions;

public static class ServiceCollectionExtensions
{
    private const string TokenHttpClient = "oauth-token";

    /// <summary>OAuth2 client credentials: a cached access token and the handler that adds it to outgoing calls.</summary>
    public static IServiceCollection AddAuthenticationClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OAuthClientOptions>().Bind(configuration.GetSection(OAuthClientOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();

        services.AddHttpClient(TokenHttpClient);
        services.AddSingleton<ITokenProvider>(provider => new ClientCredentialsTokenProvider(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(TokenHttpClient),
            provider.GetRequiredService<IOptions<OAuthClientOptions>>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<ClientCredentialsTokenProvider>>()));
        services.AddTransient<BearerTokenHandler>();

        return services;
    }
}
