using System.Net;
using System.Net.Http.Headers;
using Gateway.Tests.Support;

namespace Gateway.Tests.RateLimiting;

/// <summary>
/// End-to-end tests of the gateway's per-client rate limit, through the real pipeline (token check, YARP proxy) to a
/// stub backend.
/// </summary>
/// <remarks>
/// The permit limit is set to 3 so a test can hit it quickly. A client over its limit gets 429 with a
/// <c>Retry-After</c> header; other clients and the health probe are not affected.
/// </remarks>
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

    /// <summary>
    /// Proves the limit is per client, not global: one noisy client being throttled must not lock out a well-behaved
    /// one.
    /// </summary>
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

    /// <summary>
    /// Proves the liveness probe is never rate limited, so Docker or Kubernetes don't restart a healthy gateway just
    /// because it is busy.
    /// </summary>
    [Fact]
    public async Task HealthLive_ManyRequests_NeverRateLimited()
    {
        for (int i = 0; i <= PermitLimit * 2; i++)
        {
            using HttpResponseMessage response = await _client.GetAsync(new Uri("/health/live", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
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
}
