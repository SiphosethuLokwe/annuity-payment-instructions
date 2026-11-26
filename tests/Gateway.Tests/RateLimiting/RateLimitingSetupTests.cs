using System.Net;
using System.Net.Http.Headers;
using Gateway.Tests.Support;

namespace Gateway.Tests.RateLimiting;

public sealed class RateLimitingSetupTests : IClassFixture<StubBackend>, IDisposable
{
    private const int PermitLimit = 3;
    private const string StatusPath = "/api/v1/payment-instructions/3f2b8c1e-0000-4000-8000-000000000001";

    private readonly GatewayFactory _factory;
    private readonly HttpClient _client;

    public RateLimitingSetupTests(StubBackend backend)
    {
        _factory = new GatewayFactory(backend.Address, PermitLimit);
        _client = _factory.CreateClient();
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Proxy_ClientExceedsPermitLimit_ReturnsTooManyRequestsWithRetryAfter()
    {
        string token = TestTokens.Create(clientId: "noisy-client");
        for (int i = 0; i < PermitLimit; i++)
        {
            using HttpResponseMessage allowed = await SendAsync(token);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using HttpResponseMessage limited = await SendAsync(token);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
    }

    [Fact]
    public async Task Proxy_OneClientLimited_OtherClientStillAllowed()
    {
        string noisy = TestTokens.Create(clientId: "noisy-client");
        for (int i = 0; i <= PermitLimit; i++)
        {
            using HttpResponseMessage response = await SendAsync(noisy);
        }

        using HttpResponseMessage other = await SendAsync(TestTokens.Create(clientId: "quiet-client"));

        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public async Task HealthLive_ManyRequests_NeverRateLimited()
    {
        for (int i = 0; i <= PermitLimit * 2; i++)
        {
            using HttpResponseMessage response = await _client.GetAsync(new Uri("/health/live", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    private Task<HttpResponseMessage> SendAsync(string token)
    {
        HttpRequestMessage request = new(HttpMethod.Get, StatusPath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }
}
