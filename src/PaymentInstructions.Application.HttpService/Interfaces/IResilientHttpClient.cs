namespace PaymentInstructions.Application.HttpService.Interfaces;

/// <summary>Sends a request through a named client's resilience pipeline (retry, circuit breaker, timeout).</summary>
/// <remarks>Created by <see cref="IResilientHttpClientFactory"/>; used by <c>ApiClientBase</c>.</remarks>
public interface IResilientHttpClient
{
    Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken);
}
