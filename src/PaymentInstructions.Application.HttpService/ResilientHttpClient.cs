using PaymentInstructions.Application.HttpService.Interfaces;

namespace PaymentInstructions.Application.HttpService;

/// <summary>
/// Asks <see cref="IHttpClientFactory"/> for the named client on every send, so connection handlers are rotated and a
/// moved host (new IP behind the same name) is picked up. The pipeline itself is attached in <c>AddResilientHttpClient</c>.
/// </summary>
internal sealed class ResilientHttpClient(IHttpClientFactory httpClientFactory, string clientName) : IResilientHttpClient
{
    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        httpClientFactory.CreateClient(clientName).SendAsync(request, cancellationToken);
}
