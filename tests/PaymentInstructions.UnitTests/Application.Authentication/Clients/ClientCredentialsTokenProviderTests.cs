using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using PaymentInstructions.Application.Authentication.Clients;
using PaymentInstructions.Application.Authentication.Exceptions;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.UnitTests.Support;

namespace PaymentInstructions.UnitTests.Application.Authentication.Clients;

/// <summary>
/// Unit tests for <c>ClientCredentialsTokenProvider</c>, which gets our service's token from Keycloak (OAuth2 client
/// credentials) before calling the Payment Service.
/// </summary>
/// <remarks>
/// Proves the token is cached and reused, refreshed 30 s before it expires (300 s token, refreshed at 275 s), and
/// that a refused or unreachable Keycloak becomes a <c>TokenAcquisitionException</c>, which the Payment Service
/// client turns into "nothing was sent, retry later". A fake clock moves time forward instantly.
/// </remarks>
public sealed class ClientCredentialsTokenProviderTests
{
    /// <summary>
    /// Fake clock starting at 30 Nov 2026 08:00 UTC, so tests can jump to "just before expiry" without waiting.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero));
    /// <summary>
    /// Counts how many HTTP clients the provider asks for.
    /// </summary>
    private readonly Mock<IHttpClientFactory> _clients = new();

    /// <summary>
    /// A new HTTP client is taken from the factory for each token request (not held forever), so connection handlers
    /// can be rotated and a Keycloak that moved to a new address is picked up.
    /// </summary>
    [Fact]
    public async Task GetTokenAsync_EveryRefresh_UsesAFreshClientFromTheFactory()
    {
        StubHttpHandler handler = new StubHttpHandler()
            .Respond(HttpStatusCode.OK, """{"access_token":"token-1","expires_in":300}""")
            .Respond(HttpStatusCode.OK, """{"access_token":"token-2","expires_in":300}""");
        ClientCredentialsTokenProvider provider = Provider(handler);

        await provider.GetTokenAsync(CancellationToken.None);
        await provider.GetTokenAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromSeconds(275));
        await provider.GetTokenAsync(CancellationToken.None);

        // One client per token request (two requests), none while the cached token is reused: the factory can
        // rotate its connection handlers, so a moved identity provider (new DNS record) is picked up.
        _clients.Verify(f => f.CreateClient(ClientCredentialsTokenProvider.HttpClientName), Times.Exactly(2));
    }

    [Fact]
    public async Task GetTokenAsync_FirstCall_PostsClientCredentialsAndReturnsTheToken()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.OK, """{"access_token":"token-1","expires_in":300,"token_type":"Bearer"}""");

        string token = await Provider(handler).GetTokenAsync(CancellationToken.None);

        Assert.Equal("token-1", token);
        Assert.Contains("grant_type=client_credentials", handler.Bodies[0], StringComparison.Ordinal);
        Assert.Contains("client_id=payment-instruction-service", handler.Bodies[0], StringComparison.Ordinal);
        Assert.Contains("scope=payments.submit+payments.read", handler.Bodies[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTokenAsync_WithinLifetime_ReusesTheCachedToken()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.OK, """{"access_token":"token-1","expires_in":300}""");
        ClientCredentialsTokenProvider provider = Provider(handler);

        await provider.GetTokenAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromMinutes(4));
        string token = await provider.GetTokenAsync(CancellationToken.None);

        Assert.Equal("token-1", token);
        Assert.Single(handler.Requests);
    }

    /// <summary>
    /// At 275 s into a 300 s token, a new one is fetched, so a call never goes out with a token that expires
    /// mid-flight.
    /// </summary>
    [Fact]
    public async Task GetTokenAsync_InsideTheRefreshWindow_FetchesANewTokenEarly()
    {
        StubHttpHandler handler = new StubHttpHandler()
            .Respond(HttpStatusCode.OK, """{"access_token":"token-1","expires_in":300}""")
            .Respond(HttpStatusCode.OK, """{"access_token":"token-2","expires_in":300}""");
        ClientCredentialsTokenProvider provider = Provider(handler);

        await provider.GetTokenAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromSeconds(275));
        string token = await provider.GetTokenAsync(CancellationToken.None);

        Assert.Equal("token-2", token);
    }

    [Fact]
    public async Task GetTokenAsync_IdentityProviderRefuses_ThrowsTokenAcquisitionException()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.Unauthorized, """{"error":"invalid_client"}""");

        await Assert.ThrowsAsync<TokenAcquisitionException>(() => Provider(handler).GetTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetTokenAsync_IdentityProviderUnreachable_ThrowsTokenAcquisitionException()
    {
        StubHttpHandler handler = new StubHttpHandler().Throw(new HttpRequestException(HttpRequestError.ConnectionError, "refused"));

        await Assert.ThrowsAsync<TokenAcquisitionException>(() => Provider(handler).GetTokenAsync(CancellationToken.None));
    }

    /// <summary>
    /// Builds the provider with the stub HTTP handler standing in for Keycloak.
    /// </summary>
    private ClientCredentialsTokenProvider Provider(StubHttpHandler handler)
    {
        _clients.Setup(f => f.CreateClient(ClientCredentialsTokenProvider.HttpClientName)).Returns(() => new HttpClient(handler, disposeHandler: false));
        return new(
            _clients.Object,
            Microsoft.Extensions.Options.Options.Create(new OAuthClientOptions
            {
                TokenEndpoint = new Uri("http://keycloak/realms/annuities/protocol/openid-connect/token"),
                ClientId = "payment-instruction-service",
                ClientSecret = "secret",
                Scope = "payments.submit payments.read",
            }),
            _time,
            NullLogger<ClientCredentialsTokenProvider>.Instance);
    }
}
