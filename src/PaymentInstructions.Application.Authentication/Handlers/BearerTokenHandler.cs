using System.Net.Http.Headers;
using PaymentInstructions.Application.Authentication.Interfaces;

namespace PaymentInstructions.Application.Authentication.Handlers;

public sealed class BearerTokenHandler(ITokenProvider tokens) : DelegatingHandler
{
    private const string Scheme = "Bearer";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string token = await tokens.GetTokenAsync(cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue(Scheme, token);
        return await base.SendAsync(request, cancellationToken);
    }
}
