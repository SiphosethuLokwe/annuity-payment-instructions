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

public sealed class SecuritySetupTests : IClassFixture<StubBackend>, IDisposable
{
    private const string StatusPath = "/api/v1/payment-instructions/3f2b8c1e-0000-4000-8000-000000000001?include=history";
    private const string ReviewPath = "/api/v1/payment-instructions/3f2b8c1e-0000-4000-8000-000000000001/review";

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

    [Fact]
    public async Task Proxy_TokenForOtherAudience_ReturnsUnauthorized()
    {
        using HttpResponseMessage response = await SendAsync(TestTokens.Create(audience: "payment-service"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Proxy_TamperedSignature_ReturnsUnauthorized()
    {
        string token = TestTokens.Create();
        string tampered = string.Concat(token.AsSpan(0, token.Length - 4), "AAAA");

        using HttpResponseMessage response = await SendAsync(tampered);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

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

    [Fact]
    public async Task Proxy_PathOutsideApiRoute_ReturnsNotFound()
    {
        using HttpRequestMessage request = new(HttpMethod.Get, "/admin/payments");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create());

        using HttpResponseMessage response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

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

    [Fact]
    public async Task StatusRead_ReviewScopeOnly_ReturnsForbidden()
    {
        using HttpResponseMessage response = await SendAsync(TestTokens.Create(scope: GatewayScopes.ManualReview, clientId: "operations-console"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task HealthLive_NoToken_ReturnsOk()
    {
        using HttpResponseMessage response = await _client.GetAsync(new Uri("/health/live", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private Task<HttpResponseMessage> PostReviewAsync(string token)
    {
        HttpRequestMessage request = new(HttpMethod.Post, ReviewPath)
        {
            Content = JsonContent.Create(new { decision = "Resend", reason = "Provider confirmed it never arrived" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> SendAsync(string token)
    {
        HttpRequestMessage request = new(HttpMethod.Get, StatusPath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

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

    [Fact]
    public void AddSecurity_MetadataAddressNotConfigured_DerivesItFromAuthority()
    {
        JwtBearerOptions options = _factory.Services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);

        Assert.Equal("http://keycloak:8080/realms/annuities/.well-known/openid-configuration", options.MetadataAddress);
    }
}
