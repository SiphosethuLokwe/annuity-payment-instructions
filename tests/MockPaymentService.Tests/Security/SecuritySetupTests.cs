using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MockPaymentService.Tests.Support;

namespace MockPaymentService.Tests.Security;

/// <summary>
/// Security tests for the mock Payment Service, matching what the real one is assumed to enforce.
/// </summary>
/// <remarks>
/// POST needs <c>payments.submit</c>, GET needs <c>payments.read</c>, and the token's audience must be
/// <c>payment-service</c>. No token or wrong audience is 401; wrong scope is 403; a refused request stores nothing.
/// </remarks>
public sealed class SecuritySetupTests : IDisposable
{
    private readonly MockPaymentServiceFactory _factory = new();
    private readonly HttpClient _httpClient;
    private readonly PaymentClient _client;

    public SecuritySetupTests()
    {
        _httpClient = _factory.CreateClient();
        _client = new PaymentClient(_httpClient);
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Submit_NoToken_ReturnsUnauthorized()
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(PaymentClient.DefaultBody()),
        };
        request.Headers.Add(PaymentClient.IdempotencyKeyHeader, "P-12345");

        using HttpResponseMessage response = await _httpClient.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await _client.ListPaymentsAsync());
    }

    [Fact]
    public async Task Submit_TokenWithReadScopeOnly_ReturnsForbidden()
    {
        string token = TestTokens.Create(PaymentClient.ReadScope);

        using HttpResponseMessage response = await _client.SubmitAsync("P-12345", PaymentClient.DefaultBody(), token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await _client.ListPaymentsAsync());
    }

    /// <summary>
    /// A token issued for our own API (audience <c>payment-instruction-api</c>) must not work at the Payment Service.
    /// </summary>
    [Fact]
    public async Task Submit_TokenForOtherAudience_ReturnsUnauthorized()
    {
        string token = TestTokens.Create(PaymentClient.SubmitScope, audience: "payment-instruction-api");

        using HttpResponseMessage response = await _client.SubmitAsync("P-12345", PaymentClient.DefaultBody(), token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// Our service asks Keycloak for both scopes in one token; this proves such a token is accepted.
    /// </summary>
    [Fact]
    public async Task Submit_TokenWithBothScopes_ReturnsOk()
    {
        string token = TestTokens.Create($"{PaymentClient.SubmitScope} {PaymentClient.ReadScope}");

        using HttpResponseMessage response = await _client.SubmitAsync("P-12345", PaymentClient.DefaultBody(), token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Cancel_NoToken_ReturnsUnauthorized()
    {
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");

        using HttpResponseMessage response = await _httpClient.PostAsync(new Uri("/payments/P-12345/cancel", UriKind.Relative), null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Succeeded", (string?)(await _client.FindAdminPaymentAsync("P-12345"))?["status"]);
    }

    [Fact]
    public async Task Cancel_TokenWithReadScopeOnly_ReturnsForbidden()
    {
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");
        string token = TestTokens.Create(PaymentClient.ReadScope);

        using HttpResponseMessage response = await _client.CancelAsync("P-12345", token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("Succeeded", (string?)(await _client.FindAdminPaymentAsync("P-12345"))?["status"]);
    }

    [Fact]
    public async Task GetStatus_NoToken_ReturnsUnauthorized()
    {
        using HttpResponseMessage response = await _httpClient.GetAsync(new Uri("/payments/P-12345", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetStatus_TokenWithSubmitScopeOnly_ReturnsForbidden()
    {
        string token = TestTokens.Create(PaymentClient.SubmitScope);

        using HttpResponseMessage response = await _client.GetStatusAsync("P-12345", token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetStatus_TokenForOtherAudience_ReturnsUnauthorized()
    {
        string token = TestTokens.Create(PaymentClient.ReadScope, audience: "payment-instruction-api");

        using HttpResponseMessage response = await _client.GetStatusAsync("P-12345", token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// When <c>Auth:MetadataAddress</c> is set, signing keys are fetched from that internal address while the
    /// expected issuer stays the public authority. Needed in Docker.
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
