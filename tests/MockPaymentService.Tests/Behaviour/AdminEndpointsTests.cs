using System.Net;
using System.Net.Http.Json;
using MockPaymentService.Tests.Support;

namespace MockPaymentService.Tests.Behaviour;

public sealed class AdminEndpointsTests : IDisposable
{
    private readonly MockPaymentServiceFactory _factory = new();
    private readonly HttpClient _httpClient;
    private readonly PaymentClient _client;

    public AdminEndpointsTests()
    {
        _httpClient = _factory.CreateClient();
        _client = new PaymentClient(_httpClient);
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task EnqueueBehaviour_CountOfTwo_AppliesToNextTwoSubmissionsOnly()
    {
        await _client.EnqueueAsync("unavailable", count: 2);

        using HttpResponseMessage first = await _client.SubmitAsync("P-1");
        using HttpResponseMessage second = await _client.SubmitAsync("P-2");
        using HttpResponseMessage third = await _client.SubmitAsync("P-3");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, first.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, second.StatusCode);
        Assert.Equal(HttpStatusCode.OK, third.StatusCode);
    }

    [Fact]
    public async Task EnqueueBehaviour_ModesInOrder_AppliedFirstInFirstOut()
    {
        await _client.EnqueueAsync("reject");
        await _client.EnqueueAsync("success");

        using HttpResponseMessage first = await _client.SubmitAsync("P-1");
        using HttpResponseMessage second = await _client.SubmitAsync("P-2");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
    }

    [Fact]
    public async Task EnqueueBehaviour_UnknownMode_ReturnsBadRequest()
    {
        using HttpResponseMessage response = await _httpClient.PostAsJsonAsync("/admin/behaviour", new { mode = "explode", count = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1001)]
    public async Task EnqueueBehaviour_CountOutOfRange_ReturnsBadRequest(int count)
    {
        using HttpResponseMessage response = await _httpClient.PostAsJsonAsync("/admin/behaviour", new { mode = "reject", count });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task EnqueueBehaviour_CountOmitted_EnqueuesOne()
    {
        using HttpResponseMessage enqueued = await _httpClient.PostAsJsonAsync("/admin/behaviour", new { mode = "reject" });

        using HttpResponseMessage first = await _client.SubmitAsync("P-1");
        using HttpResponseMessage second = await _client.SubmitAsync("P-2");

        Assert.True(enqueued.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
    }

    [Fact]
    public async Task ClearBehaviour_QueuedModes_FallsBackToSuccess()
    {
        await _client.EnqueueAsync("unavailable", count: 3);

        using HttpResponseMessage cleared = await _httpClient.DeleteAsync("/admin/behaviour");
        using HttpResponseMessage response = await _client.SubmitAsync("P-1");

        Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ClearPayments_StoredPayments_RemovesThem()
    {
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");

        using HttpResponseMessage cleared = await _httpClient.DeleteAsync("/admin/payments");

        Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        Assert.Empty(await _client.ListPaymentsAsync());
        using HttpResponseMessage status = await _client.GetStatusAsync("P-12345");
        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
    }

    [Fact]
    public async Task ListPayments_StoredPayment_ReturnsLedgerFields()
    {
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");

        System.Text.Json.Nodes.JsonObject? payment = await _client.FindAdminPaymentAsync("P-12345");

        Assert.NotNull(payment);
        Assert.StartsWith("PAY-", (string?)payment["paymentId"], StringComparison.Ordinal);
        Assert.Equal("Succeeded", (string?)payment["status"]);
        Assert.Equal(1, (int?)payment["requestsReceived"]);
        Assert.Equal(1, (int?)payment["executions"]);
    }

    [Fact]
    public async Task HealthLive_NoToken_ReturnsOk()
    {
        using HttpResponseMessage response = await _httpClient.GetAsync(new Uri("/health/live", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
