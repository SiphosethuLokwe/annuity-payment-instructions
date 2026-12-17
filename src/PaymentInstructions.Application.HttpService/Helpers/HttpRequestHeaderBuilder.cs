using System.Net.Http.Headers;
using PaymentInstructions.Application.HttpService.Constants;

namespace PaymentInstructions.Application.HttpService.Helpers;

/// <summary>Adds the bearer token and any per-call headers (for example <c>Idempotency-Key</c>) to a request.</summary>
internal static class HttpRequestHeaderBuilder
{
    public static void AddStandardHeaders(HttpRequestMessage request, string? bearerToken)
    {
        if (!string.IsNullOrWhiteSpace(bearerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(RequestHeaderConstants.BearerScheme, bearerToken);
        }
    }

    public static void AddCustomHeaders(HttpRequestMessage request, IReadOnlyDictionary<string, string>? headers)
    {
        foreach ((string name, string value) in headers ?? new Dictionary<string, string>())
        {
            request.Headers.Add(name, value);
        }
    }
}
