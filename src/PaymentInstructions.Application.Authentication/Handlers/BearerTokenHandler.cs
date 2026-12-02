using System.Net.Http.Headers;
using PaymentInstructions.Application.Authentication.Interfaces;

namespace PaymentInstructions.Application.Authentication.Handlers;

/// <summary>
/// An <c>HttpClient</c> pipeline step that adds <c>Authorization: Bearer &lt;token&gt;</c> to every outgoing request.
/// </summary>
/// <remarks>
/// Added to the Payment Service client in <c>DependencyRegistration</c> (Presentation.Api), after the resilience
/// handler, so it runs inside retry, circuit breaker and timeout: each attempt gets a fresh header. Keeping it in
/// the pipeline means the client code never deals with tokens; it just sends requests.
/// </remarks>
public sealed class BearerTokenHandler(ITokenProvider tokens) : DelegatingHandler
{
    private const string Scheme = "Bearer";

    /// <summary>
    /// Gets a token (normally from the cache) and sets the header, then passes the request on. If no token can be
    /// had, <see cref="Exceptions.TokenAcquisitionException"/> is thrown here and the request is never sent.
    /// </summary>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string token = await tokens.GetTokenAsync(cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue(Scheme, token);
        return await base.SendAsync(request, cancellationToken);
    }
}
