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
    public const string HttpClientName = "oauth-token";

    private const string GrantType = "client_credentials";

    private readonly OAuthClientOptions _options = options.Value;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private string? _token;
    private DateTimeOffset _refreshAt = DateTimeOffset.MinValue;

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        if (_token is { } cached && timeProvider.GetUtcNow() < _refreshAt)
        {
            return cached;
        }

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (_token is { } refreshedMeanwhile && timeProvider.GetUtcNow() < _refreshAt)
            {
                return refreshedMeanwhile;
            }

            TokenResponse response = await RequestTokenAsync(cancellationToken);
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

    public void Dispose() => _refreshLock.Dispose();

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

    private sealed record TokenResponse
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; init; } = string.Empty;

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; init; }
    }
}
