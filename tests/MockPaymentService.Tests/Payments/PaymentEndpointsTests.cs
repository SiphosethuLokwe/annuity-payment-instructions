using System.Net;
using System.Text.Json.Nodes;
using MockPaymentService.Tests.Support;

namespace MockPaymentService.Tests.Payments;

public sealed class PaymentEndpointsTests : IDisposable
{
    private static readonly TimeSpan CompletionWait = TimeSpan.FromSeconds(10);

    private readonly MockPaymentServiceFactory _factory = new();
    private readonly PaymentClient _client;

    public PaymentEndpointsTests()
    {
        _client = new PaymentClient(_factory.CreateClient());
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Submit_EmptyBehaviourQueue_ReturnsSucceededPayment()
    {
        using HttpResponseMessage response = await _client.SubmitAsync("P-12345");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonObject body = await PaymentClient.ReadObjectAsync(response);
        Assert.StartsWith("PAY-", (string?)body["paymentId"], StringComparison.Ordinal);
        Assert.Equal("P-12345", (string?)body["reference"]);
        Assert.Equal("Succeeded", (string?)body["status"]);
        Assert.False(response.Headers.Contains(PaymentClient.IdempotentReplayedHeader));
    }

    [Fact]
    public async Task Submit_MissingIdempotencyKey_ReturnsBadRequestProblem()
    {
        using HttpResponseMessage response = await _client.SubmitAsync(null, PaymentClient.DefaultBody());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Empty(await _client.ListPaymentsAsync());
    }

    [Fact]
    public async Task Submit_InvalidBody_ReturnsBadRequest()
    {
        JsonObject body = PaymentClient.DefaultBody();
        body["amount"] = 0m;

        using HttpResponseMessage response = await _client.SubmitAsync("P-12345", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Submit_SameKeyAndBodyAgain_ReplaysStoredPaymentWithoutExecuting()
    {
        using HttpResponseMessage first = await _client.SubmitAsync("P-12345");
        JsonObject firstBody = await PaymentClient.ReadObjectAsync(first);

        using HttpResponseMessage replay = await _client.SubmitAsync("P-12345");

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal("true", Assert.Single(replay.Headers.GetValues(PaymentClient.IdempotentReplayedHeader)));
        JsonObject replayBody = await PaymentClient.ReadObjectAsync(replay);
        Assert.Equal((string?)firstBody["paymentId"], (string?)replayBody["paymentId"]);
        JsonObject? stored = await _client.FindAdminPaymentAsync("P-12345");
        Assert.NotNull(stored);
        Assert.Equal(1, (int?)stored["executions"]);
        Assert.Equal(2, (int?)stored["requestsReceived"]);
    }

    [Theory]
    [InlineData("amount")]
    [InlineData("bankAccountId")]
    public async Task Submit_SameKeyDifferentBody_ReturnsIdempotencyKeyReused(string changedField)
    {
        using HttpResponseMessage first = await _client.SubmitAsync("P-12345");
        JsonObject changed = PaymentClient.DefaultBody();
        changed[changedField] = changedField == "amount" ? JsonValue.Create(99.99m) : JsonValue.Create("BA-9999");

        using HttpResponseMessage reused = await _client.SubmitAsync("P-12345", changed);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused.StatusCode);
        JsonObject body = await PaymentClient.ReadObjectAsync(reused);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", (string?)body["reasonCode"]);
        Assert.Equal("Rejected", (string?)body["status"]);
        JsonObject? stored = await _client.FindAdminPaymentAsync("P-12345");
        Assert.Equal(1, (int?)stored?["executions"]);
    }

    [Fact]
    public async Task Submit_RejectMode_ReturnsRejectionAndStoresIt()
    {
        await _client.EnqueueAsync("reject");

        using HttpResponseMessage response = await _client.SubmitAsync("P-12345");
        using HttpResponseMessage replay = await _client.SubmitAsync("P-12345");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        JsonObject body = await PaymentClient.ReadObjectAsync(response);
        Assert.Equal("Rejected", (string?)body["status"]);
        Assert.Equal("INVALID_BANK_ACCOUNT", (string?)body["reasonCode"]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, replay.StatusCode);
        Assert.True(replay.Headers.Contains(PaymentClient.IdempotentReplayedHeader));
        JsonObject status = await PaymentClient.ReadObjectAsync(await _client.GetStatusAsync("P-12345"));
        Assert.Equal("Failed", (string?)status["status"]);
        Assert.Equal("INVALID_BANK_ACCOUNT", (string?)status["reasonCode"]);
    }

    [Fact]
    public async Task Submit_UnavailableMode_ReturnsServiceUnavailableAndStoresNothing()
    {
        await _client.EnqueueAsync("unavailable");

        using HttpResponseMessage response = await _client.SubmitAsync("P-12345");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using HttpResponseMessage status = await _client.GetStatusAsync("P-12345");
        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
        JsonObject? stored = await _client.FindAdminPaymentAsync("P-12345");
        Assert.Equal(0, (int?)stored?["executions"]);
    }

    [Fact]
    public async Task Submit_RetryAfterUnavailable_ExecutesOnce()
    {
        await _client.EnqueueAsync("unavailable");
        using HttpResponseMessage failed = await _client.SubmitAsync("P-12345");

        using HttpResponseMessage retry = await _client.SubmitAsync("P-12345");

        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.False(retry.Headers.Contains(PaymentClient.IdempotentReplayedHeader));
        JsonObject? stored = await _client.FindAdminPaymentAsync("P-12345");
        Assert.Equal(1, (int?)stored?["executions"]);
        Assert.Equal(2, (int?)stored?["requestsReceived"]);
    }

    [Fact]
    public async Task Submit_SlowMode_WaitsTimeoutDelayThenReturnsUnavailableWithoutProcessing()
    {
        await _client.EnqueueAsync("slow");

        Task<HttpResponseMessage> pending = _client.SubmitAsync("P-12345");
        await WaitUntilAsync(async () => (int?)(await _client.FindAdminPaymentAsync("P-12345"))?["requestsReceived"] == 1);

        Assert.False(pending.IsCompleted);
        using HttpResponseMessage response = await AdvanceUntilCompletedAsync(pending);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using HttpResponseMessage status = await _client.GetStatusAsync("P-12345");
        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
    }

    [Fact]
    public async Task Submit_ProcessThenTimeoutMode_StoresPaymentBeforeResponding()
    {
        await _client.EnqueueAsync("process-then-timeout");

        Task<HttpResponseMessage> pending = _client.SubmitAsync("P-12345");
        await WaitUntilAsync(async () =>
        {
            using HttpResponseMessage status = await _client.GetStatusAsync("P-12345");
            return status.StatusCode == HttpStatusCode.OK;
        });

        Assert.False(pending.IsCompleted);
        JsonObject statusBody = await PaymentClient.ReadObjectAsync(await _client.GetStatusAsync("P-12345"));
        Assert.Equal("Succeeded", (string?)statusBody["status"]);
        using HttpResponseMessage response = await AdvanceUntilCompletedAsync(pending);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonObject body = await PaymentClient.ReadObjectAsync(response);
        Assert.Equal((string?)statusBody["paymentId"], (string?)body["paymentId"]);
    }

    [Fact]
    public async Task Submit_ResendAfterProcessThenTimeout_ReplaysWithoutSecondExecution()
    {
        await _client.EnqueueAsync("process-then-timeout");
        Task<HttpResponseMessage> pending = _client.SubmitAsync("P-12345");
        await WaitUntilAsync(async () => (int?)(await _client.FindAdminPaymentAsync("P-12345"))?["executions"] == 1);

        using HttpResponseMessage resend = await _client.SubmitAsync("P-12345");

        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
        Assert.True(resend.Headers.Contains(PaymentClient.IdempotentReplayedHeader));
        using HttpResponseMessage original = await AdvanceUntilCompletedAsync(pending);
        JsonObject? stored = await _client.FindAdminPaymentAsync("P-12345");
        Assert.Equal(1, (int?)stored?["executions"]);
    }

    [Fact]
    public async Task Submit_ConcurrentRequestsWithSameKey_ExecutesExactlyOnce()
    {
        const int concurrentRequests = 20;

        HttpResponseMessage[] responses = await Task.WhenAll(
            Enumerable.Range(0, concurrentRequests).Select(_ => _client.SubmitAsync("P-12345")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        string?[] paymentIds = await Task.WhenAll(responses.Select(async r => (string?)(await PaymentClient.ReadObjectAsync(r))["paymentId"]));
        Assert.Single(paymentIds.Distinct());
        Assert.Equal(concurrentRequests - 1, responses.Count(r => r.Headers.Contains(PaymentClient.IdempotentReplayedHeader)));
        JsonObject? stored = await _client.FindAdminPaymentAsync("P-12345");
        Assert.Equal(1, (int?)stored?["executions"]);
        Assert.Equal(concurrentRequests, (int?)stored?["requestsReceived"]);
        foreach (HttpResponseMessage response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task GetStatus_UnknownReference_ReturnsNotFound()
    {
        using HttpResponseMessage response = await _client.GetStatusAsync("P-NEVER-SENT");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetStatus_SucceededPayment_ReturnsPaymentIdAndStatus()
    {
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");
        JsonObject submittedBody = await PaymentClient.ReadObjectAsync(submitted);

        using HttpResponseMessage response = await _client.GetStatusAsync("P-12345");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonObject body = await PaymentClient.ReadObjectAsync(response);
        Assert.Equal((string?)submittedBody["paymentId"], (string?)body["paymentId"]);
        Assert.Equal("P-12345", (string?)body["reference"]);
        Assert.Equal("Succeeded", (string?)body["status"]);
        Assert.Null(body["reasonCode"]);
    }

    [Fact]
    public async Task GetStatus_StatusUnavailableMode_ReturnsServiceUnavailableOnce()
    {
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");
        await _client.EnqueueAsync("status-unavailable");

        using HttpResponseMessage unavailable = await _client.GetStatusAsync("P-12345");
        using HttpResponseMessage available = await _client.GetStatusAsync("P-12345");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        Assert.Equal(HttpStatusCode.OK, available.StatusCode);
    }

    [Fact]
    public async Task Submit_StatusUnavailableQueued_DoesNotAffectSubmission()
    {
        await _client.EnqueueAsync("status-unavailable");

        using HttpResponseMessage response = await _client.SubmitAsync("P-12345");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpResponseMessage> AdvanceUntilCompletedAsync(Task<HttpResponseMessage> pending)
    {
        using CancellationTokenSource timeout = new(CompletionWait);
        while (!pending.IsCompleted)
        {
            timeout.Token.ThrowIfCancellationRequested();
            _factory.TimeProvider.Advance(TimeSpan.FromSeconds(10));
            await Task.WhenAny(pending, Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token));
        }

        return await pending;
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using CancellationTokenSource timeout = new(CompletionWait);
        while (!await condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }
}
