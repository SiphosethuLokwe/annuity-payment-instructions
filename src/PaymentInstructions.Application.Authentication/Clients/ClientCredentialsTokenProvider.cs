using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Authentication.Exceptions;
using PaymentInstructions.Application.Authentication.Interfaces;
using PaymentInstructions.Application.Models.Configuration;

namespace PaymentInstructions.Application.Authentication.Clients;

/// <summary>
/// OAuth2 client credentials. The token is cached and refreshed shortly before it expires, so the identity
/// provider is not called on every request. One caller refreshes at a time.
/// The provider lives for the whole process, so it asks the factory for a client on every token request
/// instead of keeping one: the factory rotates the underlying connection handlers, and a moved identity
/// provider (new IP behind the same name) is picked up.
/// </summary>
internal sealed class ClientCredentialsTokenProvider(
    IHttpClientFactory httpClientFactory,
    IOptions<OAuthClientOptions> options,
    TimeProvider timeProvider,
    ILogger<ClientCredentialsTokenProvider> logger) : ITokenProvider, IDisposable
{
    /// <summary>The named <c>HttpClient</c> used only to call the token endpoint (no bearer handler on it).</summary>
    public const string HttpClientName = "oauth-token";

    private const string GrantType = "client_credentials";

    private readonly OAuthClientOptions _options = options.Value;

    /// <summary>Lets only one caller ask the identity provider for a new token at a time.</summary>
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    /// <summary>The cached access token, or null before the first request.</summary>
    private string? _token;

    /// <summary>When to fetch a new token: expiry minus <c>RefreshBeforeExpiry</c> (30 s by default).</summary>
    private DateTimeOffset _refreshAt = DateTimeOffset.MinValue;

    /// <summary>
    /// Returns a valid access token: the cached one if it isn't close to expiring, otherwise a new one from the
    /// identity provider (Keycloak).
    /// </summary>
    /// <remarks>
    /// Called by <see cref="Handlers.BearerTokenHandler"/> before every Payment Service request. Throws
    /// <see cref="TokenAcquisitionException"/> if no token can be had; the Payment Service client treats that as
    /// "not sent" (<c>TOKEN_UNAVAILABLE</c>), so the request is never made without a token.
    /// </remarks>
    public async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        // Fast path: no lock while the cached token is still good, which is almost every call.
        if (_token is { } cached && timeProvider.GetUtcNow() < _refreshAt)
        {
            return cached;
        }

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            // Double check: another caller may have refreshed the token while this one waited for the lock,
            // so ten callers arriving together cause one call to Keycloak, not ten.
            if (_token is { } refreshedMeanwhile && timeProvider.GetUtcNow() < _refreshAt)
            {
                return refreshedMeanwhile;
            }

            TokenResponse response = await RequestTokenAsync(cancellationToken);
            _token = response.AccessToken;

            // Refresh a little before the real expiry, so a token never expires in the middle of a request.
            _refreshAt = timeProvider.GetUtcNow() + TimeSpan.FromSeconds(response.ExpiresIn) - _options.RefreshBeforeExpiry;
            logger.LogInformation("Obtained a token for client {ClientId}, valid for {ExpiresIn} s", _options.ClientId, response.ExpiresIn);
            return _token;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    /// <summary>Releases the refresh lock when the app shuts down (the provider is a singleton).</summary>
    public void Dispose() => _refreshLock.Dispose();

    /// <summary>
    /// Posts the client credentials grant (client id, secret from Vault, scopes) to the token endpoint and returns
    /// the token and how long it is valid.
    /// </summary>
    /// <remarks>
    /// Called only by <see cref="GetTokenAsync"/>, inside the refresh lock. A refusal (for example a wrong secret),
    /// an unreadable reply or an unreachable identity provider all become <see cref="TokenAcquisitionException"/>,
    /// so callers only have one failure to handle. A cancellation by the caller (shutdown) is not wrapped.
    /// </remarks>
    private async Task<TokenResponse> RequestTokenAsync(CancellationToken cancellationToken)
    {
        using FormUrlEncodedContent form = new(new Dictionary<string, string>
        {
            ["grant_type"] = GrantType,
            ["client_id"] = _options.ClientId,
            ["client_secret"] = _options.ClientSecret,
            ["scope"] = _options.Scope,
        });

        try
        {
            using HttpClient http = httpClientFactory.CreateClient(HttpClientName);
            using HttpResponseMessage response = await http.PostAsync(_options.TokenEndpoint, form, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new TokenAcquisitionException($"The identity provider refused client {_options.ClientId} with {(int)response.StatusCode}.");
            }

            TokenResponse? token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
            if (token is null || string.IsNullOrWhiteSpace(token.AccessToken) || token.ExpiresIn <= 0)
            {
                throw new TokenAcquisitionException("The identity provider returned an unusable token response.");
            }

            return token;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Could not obtain a token for client {ClientId}", _options.ClientId);
            throw new TokenAcquisitionException($"Could not reach the identity provider for client {_options.ClientId}.", ex);
        }
    }

    /// <summary>The two fields we need from the token endpoint's JSON reply.</summary>
    private sealed record TokenResponse
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; init; } = string.Empty;

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; init; }
    }
}
