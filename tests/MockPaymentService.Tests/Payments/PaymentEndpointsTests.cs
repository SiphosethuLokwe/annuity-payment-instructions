using System.Net;
using System.Text.Json.Nodes;
using MockPaymentService.Tests.Support;

namespace MockPaymentService.Tests.Payments;

/// <summary>
/// Tests for the mock Payment Service's <c>POST /payments</c> and <c>GET /payments/{reference}</c>: the behaviour our
/// service relies on from the real one.
/// </summary>
/// <remarks>
/// The key promise is idempotency: the same <c>Idempotency-Key</c> and body is executed once and replayed after that
/// (header <c>Idempotent-Replayed: true</c>); the same key with a different body is refused with
/// <c>IDEMPOTENCY_KEY_REUSED</c>. The failure modes let our tests reproduce the brief's scenarios, including P-12345
/// (processed, then the response is lost). A fake clock makes the slow and timeout modes finish instantly.
/// </remarks>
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

    /// <summary>
    /// A payment without an idempotency key is refused and nothing is stored, so a request that could never be safely
    /// retried is never accepted.
    /// </summary>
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

    /// <summary>
    /// The core idempotency promise: the second identical request returns the same payment id, marked as a replay,
    /// and the payment is executed only once (2 requests received, 1 execution).
    /// </summary>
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

    /// <summary>
    /// Reusing a key for a different amount or bank account is refused (422 <c>IDEMPOTENCY_KEY_REUSED</c>) and not
    /// executed. Guards against a bug paying the wrong amount under an old key.
    /// </summary>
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

    /// <summary>
    /// A business rejection is stored too: a retry gets the same rejection replayed, and the status check reports
    /// Failed with the reason.
    /// </summary>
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

    /// <summary>
    /// A 503 means "not processed": nothing executed and a status check says 404. This is why our service treats 503
    /// as safe to resend.
    /// </summary>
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

    /// <summary>
    /// After a 503, a retry with the same key is executed for the first time (not a replay), and only once.
    /// </summary>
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

    /// <summary>
    /// Slow mode holds the request open (long enough for our client to time out) and then answers 503 without
    /// processing it. Uses the fake clock to skip the wait.
    /// </summary>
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

    /// <summary>
    /// The P-12345 case: the payment is executed and visible in a status check while the response is still being held
    /// back. Our client times out, but the money has moved, so the outcome must be treated as Unknown, not resent
    /// blindly.
    /// </summary>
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

    /// <summary>
    /// If the request is sent again after that lost response, the mock replays the stored payment: still one
    /// execution. The safety net if a resend ever happens.
    /// </summary>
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

    /// <summary>
    /// Twenty identical requests at the same moment: all get the same payment id, 19 are replays, one execution.
    /// Proves the mock's idempotency is safe under a race, not just one request after another.
    /// </summary>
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

    /// <summary>
    /// 404 means "never received"; our reconciliation uses this to decide a resend is safe.
    /// </summary>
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

    /// <summary>
    /// Lets tests make one status check fail (503) to prove our reconciliation treats it as inconclusive and tries
    /// again.
    /// </summary>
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

    /// <summary>
    /// Cancelling a succeeded payment answers Cancelled with the original payment id, and the status check then
    /// reports Cancelled too. This is how our service corrects a wrong instruction before sending a new one.
    /// </summary>
    [Fact]
    public async Task Cancel_SucceededPayment_ReturnsCancelledAndStatusShowsCancelled()
    {
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");
        string? paymentId = (string?)(await PaymentClient.ReadObjectAsync(submitted))["paymentId"];

        using HttpResponseMessage response = await _client.CancelAsync("P-12345");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonObject body = await PaymentClient.ReadObjectAsync(response);
        Assert.Equal("P-12345", (string?)body["reference"]);
        Assert.Equal("Cancelled", (string?)body["status"]);
        Assert.Equal(paymentId, (string?)body["paymentId"]);
        Assert.Null(body["reasonCode"]);
        using HttpResponseMessage status = await _client.GetStatusAsync("P-12345");
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        JsonObject statusBody = await PaymentClient.ReadObjectAsync(status);
        Assert.Equal("Cancelled", (string?)statusBody["status"]);
        Assert.Equal(paymentId, (string?)statusBody["paymentId"]);
    }

    /// <summary>
    /// Cancel is idempotent: a retry after a lost response gets the same 200, not an error.
    /// </summary>
    [Fact]
    public async Task Cancel_Twice_ReturnsCancelledBothTimes()
    {
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");

        using HttpResponseMessage first = await _client.CancelAsync("P-12345");
        using HttpResponseMessage second = await _client.CancelAsync("P-12345");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        JsonObject firstBody = await PaymentClient.ReadObjectAsync(first);
        JsonObject secondBody = await PaymentClient.ReadObjectAsync(second);
        Assert.Equal("Cancelled", (string?)secondBody["status"]);
        Assert.Equal((string?)firstBody["paymentId"], (string?)secondBody["paymentId"]);
    }

    [Fact]
    public async Task Cancel_UnknownReference_ReturnsNotFound()
    {
        using HttpResponseMessage response = await _client.CancelAsync("P-NEVER-SENT");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>
    /// A rejected payment never moved money, so there is nothing to cancel: 422 <c>PAYMENT_NOT_ACTIVE</c>.
    /// </summary>
    [Fact]
    public async Task Cancel_RejectedPayment_ReturnsPaymentNotActive()
    {
        await _client.EnqueueAsync("reject");
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");

        using HttpResponseMessage response = await _client.CancelAsync("P-12345");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        JsonObject body = await PaymentClient.ReadObjectAsync(response);
        Assert.Equal("P-12345", (string?)body["reference"]);
        Assert.Equal("Rejected", (string?)body["status"]);
        Assert.Equal("PAYMENT_NOT_ACTIVE", (string?)body["reasonCode"]);
    }

    /// <summary>
    /// A cancel outage (503) changes nothing, so our service can retry it; the next call cancels.
    /// </summary>
    [Fact]
    public async Task Cancel_CancelUnavailableMode_ReturnsServiceUnavailableThenCancelsOnRetry()
    {
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");
        await _client.EnqueueAsync("cancel-unavailable");

        using HttpResponseMessage unavailable = await _client.CancelAsync("P-12345");
        JsonObject statusAfterOutage = await PaymentClient.ReadObjectAsync(await _client.GetStatusAsync("P-12345"));
        using HttpResponseMessage retry = await _client.CancelAsync("P-12345");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        Assert.Equal("application/problem+json", unavailable.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Succeeded", (string?)statusAfterOutage["status"]);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal("Cancelled", (string?)(await PaymentClient.ReadObjectAsync(retry))["status"]);
    }

    /// <summary>
    /// Too late to cancel (the payment run has started): 422 <c>CANCEL_NOT_ALLOWED</c> and the payment stays Succeeded.
    /// </summary>
    [Fact]
    public async Task Cancel_CancelRefusedMode_ReturnsCancelNotAllowedAndPaymentStaysSucceeded()
    {
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");
        await _client.EnqueueAsync("cancel-refused");

        using HttpResponseMessage response = await _client.CancelAsync("P-12345");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        JsonObject body = await PaymentClient.ReadObjectAsync(response);
        Assert.Equal("P-12345", (string?)body["reference"]);
        Assert.Equal("Succeeded", (string?)body["status"]);
        Assert.Equal("CANCEL_NOT_ALLOWED", (string?)body["reasonCode"]);
        JsonObject status = await PaymentClient.ReadObjectAsync(await _client.GetStatusAsync("P-12345"));
        Assert.Equal("Succeeded", (string?)status["status"]);
    }

    /// <summary>
    /// Resending the original instruction after a cancel replays the stored (now Cancelled) result as a 422; it never
    /// pays again and never errors.
    /// </summary>
    [Fact]
    public async Task Submit_SameKeyAndBodyAfterCancel_ReplaysCancelledResultWithoutExecuting()
    {
        using HttpResponseMessage submitted = await _client.SubmitAsync("P-12345");
        using HttpResponseMessage cancelled = await _client.CancelAsync("P-12345");

        using HttpResponseMessage resend = await _client.SubmitAsync("P-12345");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, resend.StatusCode);
        Assert.True(resend.Headers.Contains(PaymentClient.IdempotentReplayedHeader));
        JsonObject body = await PaymentClient.ReadObjectAsync(resend);
        Assert.Equal("Cancelled", (string?)body["status"]);
        JsonObject? stored = await _client.FindAdminPaymentAsync("P-12345");
        Assert.Equal(1, (int?)stored?["executions"]);
    }

    /// <summary>
    /// Moves the fake clock forward 10 seconds at a time until the held request finishes, so slow and timeout modes
    /// complete in milliseconds. Gives up after 10 real seconds.
    /// </summary>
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

    /// <summary>
    /// Polls a condition every 20 ms until it is true, or fails after 10 seconds. Used to wait for the mock to reach
    /// a state while a request is still in flight.
    /// </summary>
    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using CancellationTokenSource timeout = new(CompletionWait);
        while (!await condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }
}
