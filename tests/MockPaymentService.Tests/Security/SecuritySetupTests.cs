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

    [Fact]
    public async Task Submit_TokenForOtherAudience_ReturnsUnauthorized()
    {
        string token = TestTokens.Create(PaymentClient.SubmitScope, audience: "payment-instruction-api");

        using HttpResponseMessage response = await _client.SubmitAsync("P-12345", PaymentClient.DefaultBody(), token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Submit_TokenWithBothScopes_ReturnsOk()
    {
        string token = TestTokens.Create($"{PaymentClient.SubmitScope} {PaymentClient.ReadScope}");

        using HttpResponseMessage response = await _client.SubmitAsync("P-12345", PaymentClient.DefaultBody(), token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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
