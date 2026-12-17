using PaymentInstructions.Application.HttpService.Interfaces;

namespace PaymentInstructions.Application.HttpService;

/// <summary>Creates a <see cref="ResilientHttpClient"/> for a name registered with <c>AddResilientHttpClient</c>.</summary>
internal sealed class ResilientHttpClientFactory(IHttpClientFactory httpClientFactory) : IResilientHttpClientFactory
{
    public IResilientHttpClient Create(string name) => new ResilientHttpClient(httpClientFactory, name);
}
