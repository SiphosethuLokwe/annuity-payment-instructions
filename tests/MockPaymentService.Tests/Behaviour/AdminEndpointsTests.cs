using System.Net;
using System.Net.Http.Json;
using MockPaymentService.Tests.Support;

namespace MockPaymentService.Tests.Behaviour;

/// <summary>
/// Tests for the mock Payment Service's <c>/admin</c> endpoints, which scripted tests and demos use to make the mock
/// misbehave on purpose.
/// </summary>
/// <remarks>
/// Behaviours (reject, unavailable, slow, process-then-timeout, status-unavailable, cancel-unavailable,
/// cancel-refused) are queued and used one per request, first in first out; with an empty queue every request succeeds.
/// </remarks>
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

    /// <summary>
    /// Proves a queued behaviour is used up: two 503s, then back to normal. A test can simulate "down for two tries"
    /// exactly.
    /// </summary>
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

    /// <summary>
    /// Count must be 1 to 1000; anything else is refused rather than silently queuing nothing or flooding the queue.
    /// </summary>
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

    /// <summary>
    /// Clearing the ledger makes the mock forget payments, so a status check then returns 404. Used to reset between
    /// demo runs.
    /// </summary>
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

    /// <summary>
    /// The admin list shows how many requests arrived and how many were actually executed: the numbers that prove
    /// "sent twice, paid once".
    /// </summary>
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

    /// <summary>
    /// The admin list shows a cancelled payment as Cancelled and counts every cancel request that reached it.
    /// </summary>
    [Fact]
    public async Task ListPayments_CancelledPayment_ShowsCancelledStatusAndCancelRequests()
    {
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");
        using HttpResponseMessage first = await _client.CancelAsync("P-12345");
        using HttpResponseMessage second = await _client.CancelAsync("P-12345");

        System.Text.Json.Nodes.JsonObject? payment = await _client.FindAdminPaymentAsync("P-12345");

        Assert.NotNull(payment);
        Assert.Equal("Cancelled", (string?)payment["status"]);
        Assert.Equal(2, (int?)payment["cancelRequests"]);
        Assert.Equal(1, (int?)payment["executions"]);
    }

    /// <summary>
    /// The liveness probe needs no token.
    /// </summary>
    [Fact]
    public async Task HealthLive_NoToken_ReturnsOk()
    {
        using HttpResponseMessage response = await _httpClient.GetAsync(new Uri("/health/live", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
