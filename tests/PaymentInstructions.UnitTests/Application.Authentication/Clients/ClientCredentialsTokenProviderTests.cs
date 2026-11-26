using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using PaymentInstructions.Application.Authentication.Clients;
using PaymentInstructions.Application.Authentication.Exceptions;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.UnitTests.Support;

namespace PaymentInstructions.UnitTests.Application.Authentication.Clients;

public sealed class ClientCredentialsTokenProviderTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero));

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

    private ClientCredentialsTokenProvider Provider(StubHttpHandler handler) =>
        new(
            new HttpClient(handler),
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
