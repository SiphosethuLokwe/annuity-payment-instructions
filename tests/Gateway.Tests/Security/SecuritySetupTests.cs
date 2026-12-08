using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Gateway.Security;
using Gateway.Tests.Support;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Gateway.Tests.Security;

/// <summary>
/// End-to-end security tests for the gateway: what gets through to the backend and what is stopped at the door.
/// </summary>
/// <remarks>
/// Covers: no token (401), wrong audience (401), tampered signature (401), missing scope (403), read scope can't
/// review and review scope can't read (403), only the API route is proxied (404 otherwise), and a valid request
/// reaches the backend unchanged, token included, so the service can check it again.
/// </remarks>
public sealed class SecuritySetupTests : IClassFixture<StubBackend>, IDisposable
{
    private const string StatusPath = "/api/v1/payment-instructions/3f2b8c1e-0000-4000-8000-000000000001?include=history";
    private const string ReviewPath = "/api/v1/payment-instructions/3f2b8c1e-0000-4000-8000-000000000001/review";
    private const string CancelPath = "/api/v1/payment-instructions/3f2b8c1e-0000-4000-8000-000000000001/cancel";

    private readonly GatewayFactory _factory;
    private readonly HttpClient _client;

    public SecuritySetupTests(StubBackend backend)
    {
        _factory = new GatewayFactory(backend.Address);
        _client = _factory.CreateClient();
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Proxy_NoToken_ReturnsUnauthorized()
    {
        using HttpResponseMessage response = await _client.GetAsync(new Uri(StatusPath, UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Proxy_TokenWithoutReadScope_ReturnsForbidden()
    {
        using HttpResponseMessage response = await SendAsync(TestTokens.Create(scope: "payments.submit"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>
    /// A token issued for the Payment Service must not open our API. Guards against a token meant for one system
    /// being replayed against another.
    /// </summary>
    [Fact]
    public async Task Proxy_TokenForOtherAudience_ReturnsUnauthorized()
    {
        using HttpResponseMessage response = await SendAsync(TestTokens.Create(audience: "payment-service"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// Changes the last characters of the signature. Proves the gateway checks the signature and doesn't just read
    /// the claims.
    /// </summary>
    [Fact]
    public async Task Proxy_TamperedSignature_ReturnsUnauthorized()
    {
        string token = TestTokens.Create();
        string tampered = string.Concat(token.AsSpan(0, token.Length - 4), "AAAA");

        using HttpResponseMessage response = await SendAsync(tampered);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// Proves YARP forwards the exact path, query string and <c>Authorization</c> header, so the service behind the
    /// gateway can validate the same token again (defence in depth).
    /// </summary>
    [Fact]
    public async Task Proxy_ValidToken_ForwardsPathAndAuthorizationHeaderUnchanged()
    {
        string token = TestTokens.Create();

        using HttpResponseMessage response = await SendAsync(token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        EchoedRequest? echoed = await response.Content.ReadFromJsonAsync<EchoedRequest>();
        Assert.NotNull(echoed);
        Assert.Equal(StatusPath, echoed.Path);
        Assert.Equal($"Bearer {token}", echoed.Authorization);
    }

    /// <summary>
    /// Proves only the configured API route is proxied: anything else, even with a valid token, is not passed to the
    /// backend.
    /// </summary>
    [Fact]
    public async Task Proxy_PathOutsideApiRoute_ReturnsNotFound()
    {
        using HttpRequestMessage request = new(HttpMethod.Get, "/admin/payments");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create());

        using HttpResponseMessage response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>
    /// Least privilege: a client that may only read statuses must not be able to make manual-review decisions.
    /// </summary>
    [Fact]
    public async Task Review_ReadScopeOnly_ReturnsForbidden()
    {
        using HttpResponseMessage response = await PostReviewAsync(TestTokens.Create());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Review_ReviewScope_IsForwarded()
    {
        using HttpResponseMessage response = await PostReviewAsync(TestTokens.Create(scope: GatewayScopes.ManualReview, clientId: "operations-console"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        EchoedRequest? echoed = await response.Content.ReadFromJsonAsync<EchoedRequest>();
        Assert.Equal(ReviewPath, echoed!.Path);
    }

    /// <summary>
    /// Cancelling is a payment decision too: the catch-all API route must not let a read-only client through.
    /// </summary>
    [Fact]
    public async Task Cancel_ReadScopeOnly_ReturnsForbidden()
    {
        using HttpResponseMessage response = await PostAsync(CancelPath, TestTokens.Create());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Cancel_ReviewScope_IsForwarded()
    {
        using HttpResponseMessage response = await PostAsync(CancelPath, TestTokens.Create(scope: GatewayScopes.ManualReview, clientId: "operations-console"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        EchoedRequest? echoed = await response.Content.ReadFromJsonAsync<EchoedRequest>();
        Assert.Equal(CancelPath, echoed!.Path);
    }

    /// <summary>
    /// The reverse: the review scope alone does not grant reading statuses. Each scope opens exactly one thing.
    /// </summary>
    [Fact]
    public async Task StatusRead_ReviewScopeOnly_ReturnsForbidden()
    {
        using HttpResponseMessage response = await SendAsync(TestTokens.Create(scope: GatewayScopes.ManualReview, clientId: "operations-console"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>
    /// The liveness probe needs no token, because Docker and Kubernetes call it without one.
    /// </summary>
    [Fact]
    public async Task HealthLive_NoToken_ReturnsOk()
    {
        using HttpResponseMessage response = await _client.GetAsync(new Uri("/health/live", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// Posts a manual-review "Resend" decision through the gateway with the given token.
    /// </summary>
    private Task<HttpResponseMessage> PostReviewAsync(string token)
    {
        HttpRequestMessage request = new(HttpMethod.Post, ReviewPath)
        {
            Content = JsonContent.Create(new { decision = "Resend", reason = "Provider confirmed it never arrived" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    /// <summary>
    /// Posts a cancel request with a reason through the gateway with the given token.
    /// </summary>
    private Task<HttpResponseMessage> PostAsync(string path, string token)
    {
        HttpRequestMessage request = new(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new { reason = "Amount corrected by the annuity team" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    /// <summary>
    /// Sends a status GET through the gateway with the given bearer token.
    /// </summary>
    private Task<HttpResponseMessage> SendAsync(string token)
    {
        HttpRequestMessage request = new(HttpMethod.Get, StatusPath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    /// <summary>
    /// When <c>Auth:MetadataAddress</c> is set, the gateway fetches Keycloak's signing keys from that internal
    /// address while still expecting tokens issued by the public authority. Needed in Docker, where the issuer URL in
    /// tokens and the address the gateway can reach differ.
    /// </summary>
    [Fact]
    public void AddSecurity_MetadataAddressConfigured_UsesItForDiscovery()
    {
        const string internalMetadata = "http://keycloak-internal:8080/realms/annuities/.well-known/openid-configuration";
        using WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Auth:MetadataAddress"] = internalMetadata })));

        JwtBearerOptions options = factory.Services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);

        Assert.Equal(internalMetadata, options.MetadataAddress);
        Assert.Equal("http://keycloak:8080/realms/annuities", options.Authority);
    }

    /// <summary>
    /// Without an override, the discovery address is the standard <c>.well-known/openid-configuration</c> under the
    /// authority.
    /// </summary>
    [Fact]
    public void AddSecurity_MetadataAddressNotConfigured_DerivesItFromAuthority()
    {
        JwtBearerOptions options = _factory.Services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);

        Assert.Equal("http://keycloak:8080/realms/annuities/.well-known/openid-configuration", options.MetadataAddress);
    }
}
