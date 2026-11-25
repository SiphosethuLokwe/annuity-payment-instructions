using System.Net;
using System.Net.Http.Json;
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
}
