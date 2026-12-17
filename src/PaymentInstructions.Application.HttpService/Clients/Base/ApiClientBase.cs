using System.Net.Http.Json;
using System.Text.Json;
using PaymentInstructions.Application.HttpService.Helpers;
using PaymentInstructions.Application.HttpService.Interfaces;

namespace PaymentInstructions.Application.HttpService.Clients.Base;

/// <summary>
/// The base of every outgoing API client (TFG <c>ApiClientBase</c>): builds requests and sends them through the named
/// resilient client, so retry, circuit breaker and timeout come from <c>AddResilientHttpClient</c>.
/// </summary>
/// <remarks>
/// Unlike TFG's base it hands back the raw response instead of deserialising and throwing on errors: the Payment
/// Service client must classify every status code itself (paid, refused, not sent, or unknown). The bearer token is
/// passed per request rather than held in a property, because one client instance serves concurrent workers.
/// </remarks>
public abstract class ApiClientBase(IResilientHttpClientFactory resilientHttpClientFactory, string clientName)
{
    protected Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        resilientHttpClientFactory.Create(clientName).SendAsync(request, cancellationToken);

    protected static HttpRequestMessage BuildRequestWithJsonBody<TRequest>(
        HttpMethod method, string url, TRequest body, string? bearerToken, IReadOnlyDictionary<string, string>? headers = null)
    {
        HttpRequestMessage request = BuildRequestWithoutBody(method, url, bearerToken, headers);
        request.Content = JsonContent.Create(body);
        return request;
    }

    protected static HttpRequestMessage BuildRequestWithoutBody(
        HttpMethod method, string url, string? bearerToken, IReadOnlyDictionary<string, string>? headers = null)
    {
        HttpRequestMessage request = new(method, url);
        HttpRequestHeaderBuilder.AddStandardHeaders(request, bearerToken);
        HttpRequestHeaderBuilder.AddCustomHeaders(request, headers);
        return request;
    }

    protected static HttpRequestMessage BuildRequestWithFormBody(HttpMethod method, Uri url, IReadOnlyDictionary<string, string> form) =>
        new(method, url) { Content = new FormUrlEncodedContent(form) };

    /// <summary>Reads the JSON body, or returns null if it isn't valid JSON, so a bad body becomes an outcome, not a crash.</summary>
    protected static async Task<TResponse?> ReadJsonOrDefaultAsync<TResponse>(HttpResponseMessage response, CancellationToken cancellationToken)
        where TResponse : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
