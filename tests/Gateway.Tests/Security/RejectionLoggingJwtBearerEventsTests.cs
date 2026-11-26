using System.Net;
using System.Net.Http.Headers;
using Gateway.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Gateway.Tests.Security;

public sealed class RejectionLoggingJwtBearerEventsTests : IClassFixture<StubBackend>, IDisposable
{
    private const string StatusPath = "/api/v1/payment-instructions/3f2b8c1e-0000-4000-8000-000000000001";

    private readonly GatewayFactory _factory;
    private readonly HttpClient _client;

    public RejectionLoggingJwtBearerEventsTests(StubBackend backend)
    {
        _factory = new GatewayFactory(backend.Address, permitLimit: 1);
        _client = _factory.CreateClient();
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Challenge_NoToken_LogsMissingTokenAtInformation()
    {
        using HttpResponseMessage response = await _client.GetAsync(new Uri(StatusPath, UriKind.Relative));

        CapturedLog log = Assert.Single(RejectionLogs(), l => l.Message.Contains("401", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, log.Level);
        Assert.Contains("MissingToken", log.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Challenge_WrongAudience_LogsFailureTypeWithoutToken()
    {
        string token = TestTokens.Create(audience: "payment-service");

        using HttpResponseMessage response = await SendAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        CapturedLog log = Assert.Single(RejectionLogs(), l => l.Message.Contains("401", StringComparison.Ordinal));
        Assert.Contains("SecurityTokenInvalidAudienceException", log.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_factory.LoggerProvider.Logs, l => l.Message.Contains(token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Forbidden_MissingScope_LogsClientAtInformation()
    {
        using HttpResponseMessage response = await SendAsync(TestTokens.Create(scope: "payments.read", clientId: "finance"));

        CapturedLog log = Assert.Single(RejectionLogs(), l => l.Message.Contains("403", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, log.Level);
        Assert.Contains("finance", log.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RateLimit_Exceeded_LogsPartitionAtInformation()
    {
        string token = TestTokens.Create(clientId: "dashboard");
        using HttpResponseMessage allowed = await SendAsync(token);

        using HttpResponseMessage limited = await SendAsync(token);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        CapturedLog log = Assert.Single(RejectionLogs(), l => l.Message.Contains("429", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, log.Level);
        Assert.Contains("client:dashboard", log.Message, StringComparison.Ordinal);
    }

    private IEnumerable<CapturedLog> RejectionLogs() =>
        _factory.LoggerProvider.Logs.Where(l => l.Message.StartsWith("Rejected ", StringComparison.Ordinal));

    private Task<HttpResponseMessage> SendAsync(string token)
    {
        HttpRequestMessage request = new(HttpMethod.Get, StatusPath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }
}
