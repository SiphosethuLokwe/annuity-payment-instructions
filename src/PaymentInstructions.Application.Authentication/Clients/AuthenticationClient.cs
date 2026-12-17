using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Authentication.Constants;
using PaymentInstructions.Application.Authentication.Exceptions;
using PaymentInstructions.Application.Authentication.Interfaces;
using PaymentInstructions.Application.Authentication.Response.V1;
using PaymentInstructions.Application.HttpService.Clients.Base;
using PaymentInstructions.Application.HttpService.Interfaces;
using PaymentInstructions.Application.Models.Configuration;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace PaymentInstructions.Application.Authentication.Clients;

/// <summary>
/// OAuth2 client credentials against Keycloak. The token is cached and refreshed shortly before it expires, so the
/// identity provider is not called on every request; one caller refreshes at a time.
/// </summary>
/// <remarks>
/// Called by <c>PaymentClient</c> before every Payment Service request. Throws <see cref="TokenAcquisitionException"/>
/// if no token can be had; <c>PaymentClient</c> treats that as "not sent" (<c>TOKEN_UNAVAILABLE</c>), so a request is
/// never made without a token. Goes through the resilient client <see cref="AuthenticationClientConstants.HttpClientName"/>
/// (timeout and circuit breaker; a POST is not retried).
/// </remarks>
internal sealed class AuthenticationClient(
    IResilientHttpClientFactory resilientHttpClientFactory,
    IOptions<OAuthClientOptions> options,
    TimeProvider timeProvider,
    ILogger<AuthenticationClient> logger)
    : ApiClientBase(resilientHttpClientFactory, AuthenticationClientConstants.HttpClientName), IAuthenticationClient, IDisposable
{
    private readonly OAuthClientOptions _options = options.Value;

    /// <summary>Lets only one caller ask the identity provider for a new token at a time.</summary>
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private string? _token;

    /// <summary>When to fetch a new token: expiry minus <c>RefreshBeforeExpiry</c> (30 s by default).</summary>
    private DateTimeOffset _refreshAt = DateTimeOffset.MinValue;

    public async Task<string> GetBearerTokenAsync(CancellationToken cancellationToken)
    {
        // Fast path: no lock while the cached token is still good, which is almost every call.
        if (_token is { } cached && timeProvider.GetUtcNow() < _refreshAt)
        {
            return cached;
        }

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            // Another caller may have refreshed while this one waited, so ten callers together cause one call to Keycloak.
            if (_token is { } refreshedMeanwhile && timeProvider.GetUtcNow() < _refreshAt)
            {
                return refreshedMeanwhile;
            }

            AuthenticationResponse response = await RequestTokenAsync(cancellationToken);
            _token = response.AccessToken;
            _refreshAt = timeProvider.GetUtcNow() + TimeSpan.FromSeconds(response.ExpiresIn) - _options.RefreshBeforeExpiry;
            logger.LogInformation("Obtained a token for client {ClientId}, valid for {ExpiresIn} s", _options.ClientId, response.ExpiresIn);
            return _token;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    /// <summary>Releases the refresh lock when the app shuts down (the client is a singleton).</summary>
    public void Dispose() => _refreshLock.Dispose();

    /// <summary>
    /// Posts the client credentials grant and returns the token. A refusal, an unreadable reply, an open circuit, a
    /// timeout or an unreachable identity provider all become <see cref="TokenAcquisitionException"/>. A cancellation by
    /// the caller (shutdown) is not wrapped.
    /// </summary>
    private async Task<AuthenticationResponse> RequestTokenAsync(CancellationToken cancellationToken)
    {
        Dictionary<string, string> form = new()
        {
            [AuthenticationClientConstants.GrantTypeKey] = AuthenticationClientConstants.ClientCredentialsGrantType,
            [AuthenticationClientConstants.ClientIdKey] = _options.ClientId,
            [AuthenticationClientConstants.ClientSecretKey] = _options.ClientSecret,
            [AuthenticationClientConstants.ScopeKey] = _options.Scope,
        };

        try
        {
            using HttpRequestMessage request = BuildRequestWithFormBody(HttpMethod.Post, _options.TokenEndpoint, form);
            using HttpResponseMessage response = await SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new TokenAcquisitionException($"The identity provider refused client {_options.ClientId} with {(int)response.StatusCode}.");
            }

            AuthenticationResponse? token = await ReadJsonOrDefaultAsync<AuthenticationResponse>(response, cancellationToken);
            if (token is null || string.IsNullOrWhiteSpace(token.AccessToken) || token.ExpiresIn <= 0)
            {
                throw new TokenAcquisitionException("The identity provider returned an unusable token response.");
            }

            return token;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or BrokenCircuitException or TimeoutRejectedException
                                   || ex is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Could not obtain a token for client {ClientId}", _options.ClientId);
            throw new TokenAcquisitionException($"Could not reach the identity provider for client {_options.ClientId}.", ex);
        }
    }
}
