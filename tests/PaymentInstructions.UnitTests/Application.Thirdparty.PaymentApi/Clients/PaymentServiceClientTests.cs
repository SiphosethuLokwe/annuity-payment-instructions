using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PaymentInstructions.Application.Authentication.Exceptions;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Clients;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Extensions;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.UnitTests.Support;

namespace PaymentInstructions.UnitTests.Application.Thirdparty.PaymentApi.Clients;

/// <summary>
/// Unit tests for <c>PaymentServiceClient</c>: how each Payment Service response is classified. This is the heart of
/// "never pay twice".
/// </summary>
/// <remarks>
/// Three buckets: definitely not processed, so safe to retry (TransientFailure); definitely refused (Rejected); and
/// could have been processed, so check before doing anything (Unknown). Some tests go through the real Polly pipeline
/// to prove the POST is never retried automatically while the read-only GET is.
/// </remarks>
public sealed class PaymentServiceClientTests
{
    /// <summary>
    /// The P-12345 payment used by every submit test.
    /// </summary>
    private static readonly PaymentSubmission Submission = new()
    {
        Reference = "P-12345",
        AnnuityId = "ANN-100245",
        Amount = 18500.00m,
        Currency = "ZAR",
        Frequency = "MONTHLY",
        PaymentDay = 25,
        BankAccountId = "BA-4598",
    };

    [Fact]
    public async Task SubmitAsync_Success_SendsTheReferenceAsTheIdempotencyKeyAndIsAccepted()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.OK, """{"paymentId":"PAY-889","reference":"P-12345","status":"Succeeded"}""");

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.Accepted, outcome.Kind);
        Assert.Equal("PAY-889", outcome.ExternalPaymentId);
        HttpRequestMessage request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/payments", request.RequestUri!.AbsolutePath);
        Assert.Equal(["P-12345"], request.Headers.GetValues(PaymentServiceHeaders.IdempotencyKey));
        using JsonDocument body = JsonDocument.Parse(handler.Bodies[0]);
        Assert.Equal(18500.00m, body.RootElement.GetProperty("amount").GetDecimal());
        Assert.Equal("BA-4598", body.RootElement.GetProperty("bankAccountId").GetString());
    }

    [Fact]
    public async Task SubmitAsync_BusinessRejection_IsRejectedWithTheReasonCode()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.UnprocessableEntity, """{"reference":"P-12345","status":"Rejected","reasonCode":"INVALID_BANK_ACCOUNT"}""");

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.Rejected, outcome.Kind);
        Assert.Equal("INVALID_BANK_ACCOUNT", outcome.Code);
    }

    /// <summary>
    /// <c>IDEMPOTENCY_KEY_REUSED</c> means the Payment Service already has something under this reference, so it is
    /// not treated as a clean rejection: it goes to Unknown and the status is checked.
    /// </summary>
    [Fact]
    public async Task SubmitAsync_IdempotencyKeyReusedWithADifferentBody_IsUnknownNotRejected()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.UnprocessableEntity, """{"reference":"P-12345","status":"Rejected","reasonCode":"IDEMPOTENCY_KEY_REUSED"}""");

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.Unknown, outcome.Kind);
    }

    /// <summary>
    /// A 500, 502, 504 or 501 can come back after the payment was already processed, so they mean Unknown, not
    /// "retry".
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    [InlineData(HttpStatusCode.NotImplemented)]
    public async Task SubmitAsync_ServerErrorThatMayFollowProcessing_IsUnknownSoItIsCheckedFirst(HttpStatusCode status)
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(status);

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.Unknown, outcome.Kind);
        Assert.Equal($"HTTP_{(int)status}", outcome.Code);
    }

    /// <summary>
    /// 503, 429, 408, 401 and 403 mean the request was turned away before processing, so a retry later is safe.
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task SubmitAsync_NotProcessedResponses_AreTransient(HttpStatusCode status)
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(status);

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.TransientFailure, outcome.Kind);
        Assert.Equal($"HTTP_{(int)status}", outcome.Code);
    }

    /// <summary>
    /// A 409 may mean the same request is already being processed, so check first.
    /// </summary>
    [Fact]
    public async Task SubmitAsync_Conflict_IsUnknownSoItIsCheckedFirst()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.Conflict);

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.Unknown, outcome.Kind);
    }

    /// <summary>
    /// The connection was never made, so the request can't have arrived: safe to retry.
    /// </summary>
    [Fact]
    public async Task SubmitAsync_ConnectionRefused_IsTransientBecauseNothingWasSent()
    {
        StubHttpHandler handler = new StubHttpHandler().Throw(new HttpRequestException(HttpRequestError.ConnectionError, "refused"));

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.TransientFailure, outcome.Kind);
        Assert.Equal(PaymentServiceOutcomeCodes.ConnectionRefused, outcome.Code);
    }

    /// <summary>
    /// The request went out and the connection dropped before the answer, so it may have been processed: Unknown.
    /// </summary>
    [Fact]
    public async Task SubmitAsync_ConnectionDroppedAfterSending_IsUnknown()
    {
        StubHttpHandler handler = new StubHttpHandler().Throw(new HttpRequestException(HttpRequestError.ResponseEnded, "dropped"));

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.Unknown, outcome.Kind);
        Assert.Equal(PaymentServiceOutcomeCodes.ConnectionDropped, outcome.Code);
    }

    /// <summary>
    /// If Keycloak can't give us a token, the request is never sent, so it is a safe retry.
    /// </summary>
    [Fact]
    public async Task SubmitAsync_TokenUnavailable_IsTransientBecauseNothingWasSent()
    {
        StubHttpHandler handler = new StubHttpHandler().Throw(new TokenAcquisitionException("idp down"));

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.TransientFailure, outcome.Kind);
        Assert.Equal(PaymentServiceOutcomeCodes.TokenUnavailable, outcome.Code);
    }

    /// <summary>
    /// Through the real Polly pipeline: the call times out, the result is Unknown, and exactly one request was sent.
    /// The POST is never retried automatically.
    /// </summary>
    [Fact]
    public async Task SubmitAsync_ThroughTheResiliencePipeline_TimeoutIsUnknownAndThePostIsNeverRetried()
    {
        StubHttpHandler handler = new StubHttpHandler().Hang().Respond(HttpStatusCode.OK);

        SubmissionOutcome outcome = await PipelineClient(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.Unknown, outcome.Kind);
        Assert.Equal(PaymentServiceOutcomeCodes.Timeout, outcome.Code);
        Assert.Single(handler.Requests);
    }

    /// <summary>
    /// Even a 503 (safe to retry) is not retried inside the call; the retry is scheduled in the database instead, so
    /// it survives a restart and has backoff.
    /// </summary>
    [Fact]
    public async Task SubmitAsync_ThroughTheResiliencePipeline_ServerErrorIsNotRetriedInProcess()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.ServiceUnavailable).Respond(HttpStatusCode.OK);

        SubmissionOutcome outcome = await PipelineClient(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.TransientFailure, outcome.Kind);
        Assert.Single(handler.Requests);
    }

    /// <summary>
    /// The status GET only reads, so Polly may retry it straight away: a 503 then a 200 gives the answer in one call.
    /// </summary>
    [Fact]
    public async Task GetStatusAsync_ThroughTheResiliencePipeline_RetriesTransientErrorsBecauseReadsAreSafe()
    {
        StubHttpHandler handler = new StubHttpHandler()
            .Respond(HttpStatusCode.ServiceUnavailable)
            .Respond(HttpStatusCode.OK, """{"paymentId":"PAY-889","reference":"P-12345","status":"Succeeded"}""");

        StatusLookup lookup = await PipelineClient(handler).GetStatusAsync("P-12345", CancellationToken.None);

        Assert.Equal(StatusLookupKind.Succeeded, lookup.Kind);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task GetStatusAsync_Succeeded_ReturnsTheExternalId()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.OK, """{"paymentId":"PAY-889","reference":"P-12345","status":"Succeeded"}""");

        StatusLookup lookup = await Client(handler).GetStatusAsync("P-12345", CancellationToken.None);

        Assert.Equal(StatusLookupKind.Succeeded, lookup.Kind);
        Assert.Equal("PAY-889", lookup.ExternalPaymentId);
        Assert.Equal("/payments/P-12345", handler.Requests[0].RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetStatusAsync_Failed_ReturnsTheReason()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.OK, """{"reference":"P-12345","status":"Failed","reasonCode":"INVALID_BANK_ACCOUNT"}""");

        StatusLookup lookup = await Client(handler).GetStatusAsync("P-12345", CancellationToken.None);

        Assert.Equal(StatusLookupKind.Failed, lookup.Kind);
        Assert.Equal("INVALID_BANK_ACCOUNT", lookup.Code);
    }

    /// <summary>
    /// 404 on the status check means the Payment Service never received the payment, which reconciliation uses to
    /// resend safely.
    /// </summary>
    [Fact]
    public async Task GetStatusAsync_NotFound_MeansNeverReceived()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.NotFound);

        StatusLookup lookup = await Client(handler).GetStatusAsync("P-12345", CancellationToken.None);

        Assert.Equal(StatusLookupKind.NotFound, lookup.Kind);
    }

    [Fact]
    public async Task GetStatusAsync_ServiceDown_IsInconclusive()
    {
        StubHttpHandler handler = new StubHttpHandler().Throw(new HttpRequestException(HttpRequestError.ConnectionError, "refused"));

        StatusLookup lookup = await Client(handler).GetStatusAsync("P-12345", CancellationToken.None);

        Assert.Equal(StatusLookupKind.Inconclusive, lookup.Kind);
    }

    /// <summary>
    /// Still "Processing" is not an answer yet; check again later.
    /// </summary>
    [Fact]
    public async Task GetStatusAsync_StillProcessing_IsInconclusive()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.OK, """{"reference":"P-12345","status":"Processing"}""");

        StatusLookup lookup = await Client(handler).GetStatusAsync("P-12345", CancellationToken.None);

        Assert.Equal(StatusLookupKind.Inconclusive, lookup.Kind);
    }

    [Fact]
    public async Task CancelAsync_Confirmed_IsCancelledAndPostsToTheCancelRoute()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.OK, """{"reference":"P-12345","status":"Cancelled","paymentId":"PAY-1"}""");

        CancelOutcome outcome = await Client(handler).CancelAsync("P-12345", CancellationToken.None);

        Assert.Equal(CancelOutcomeKind.Cancelled, outcome.Kind);
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.Equal("/payments/P-12345/cancel", handler.Requests[0].RequestUri!.AbsolutePath);
    }

    /// <summary>
    /// The Payment Service answered and said no (for example the payment run has started): a clear refusal, with its reason.
    /// </summary>
    [Fact]
    public async Task CancelAsync_Refused_ReturnsTheReason()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.UnprocessableEntity, """{"reference":"P-12345","status":"Succeeded","reasonCode":"CANCEL_NOT_ALLOWED"}""");

        CancelOutcome outcome = await Client(handler).CancelAsync("P-12345", CancellationToken.None);

        Assert.Equal(CancelOutcomeKind.Refused, outcome.Kind);
        Assert.Equal("CANCEL_NOT_ALLOWED", outcome.Code);
    }

    /// <summary>
    /// A refusal without a usable reason still needs a code: the HTTP status. And a code longer than the column
    /// (100) is cut, so saving it can't fail and leave the cancel retrying for ever.
    /// </summary>
    [Theory]
    [InlineData("""{"reasonCode":""}""", "HTTP_422")]
    [InlineData("""{"reasonCode":"   "}""", "HTTP_422")]
    [InlineData("{}", "HTTP_422")]
    public async Task CancelAsync_RefusedWithoutAReason_UsesTheHttpStatus(string body, string expectedCode)
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.UnprocessableEntity, body);

        CancelOutcome outcome = await Client(handler).CancelAsync("P-12345", CancellationToken.None);

        Assert.Equal(CancelOutcomeKind.Refused, outcome.Kind);
        Assert.Equal(expectedCode, outcome.Code);
    }

    [Fact]
    public async Task CancelAsync_RefusedWithAVeryLongReason_IsCutToTheColumnLength()
    {
        string longCode = new('X', 150);
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.UnprocessableEntity, $$"""{"reasonCode":"{{longCode}}"}""");

        CancelOutcome outcome = await Client(handler).CancelAsync("P-12345", CancellationToken.None);

        Assert.Equal(100, outcome.Code.Length);
    }

    /// <summary>
    /// PAYMENT_NOT_ACTIVE: the Payment Service holds the payment as rejected, so nothing is live to cancel. That is
    /// not a "no", it is the same as 404.
    /// </summary>
    [Fact]
    public async Task CancelAsync_PaymentNotActive_IsNotLive()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.UnprocessableEntity, """{"reference":"P-12345","status":"Rejected","reasonCode":"PAYMENT_NOT_ACTIVE"}""");

        CancelOutcome outcome = await Client(handler).CancelAsync("P-12345", CancellationToken.None);

        Assert.Equal(CancelOutcomeKind.NotLive, outcome.Kind);
        Assert.Equal("PAYMENT_NOT_ACTIVE", outcome.Code);
    }

    [Fact]
    public async Task CancelAsync_NotFound_MeansThePaymentServiceHasNoSuchPayment()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.NotFound);

        CancelOutcome outcome = await Client(handler).CancelAsync("P-12345", CancellationToken.None);

        Assert.Equal(CancelOutcomeKind.NotLive, outcome.Kind);
    }

    /// <summary>
    /// No clear answer: try again later. Safe, because cancelling twice leaves it cancelled. A 200 that doesn't say
    /// Cancelled isn't proof either, and 409 means a request for this reference is still being processed.
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}")]
    [InlineData(HttpStatusCode.GatewayTimeout, "{}")]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
    [InlineData(HttpStatusCode.Conflict, """{"reasonCode":"REQUEST_IN_PROGRESS"}""")]
    [InlineData(HttpStatusCode.OK, """{"reference":"P-12345","status":"Succeeded"}""")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task CancelAsync_NoClearAnswer_IsInconclusive(HttpStatusCode status, string body)
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(status, body);

        CancelOutcome outcome = await Client(handler).CancelAsync("P-12345", CancellationToken.None);

        Assert.Equal(CancelOutcomeKind.Inconclusive, outcome.Kind);
    }

    [Fact]
    public async Task CancelAsync_Timeout_IsInconclusive()
    {
        StubHttpHandler handler = new StubHttpHandler().Throw(new TaskCanceledException("timed out"));

        CancelOutcome outcome = await Client(handler).CancelAsync("P-12345", CancellationToken.None);

        Assert.Equal(CancelOutcomeKind.Inconclusive, outcome.Kind);
        Assert.Equal("TIMEOUT", outcome.Code);
    }

    /// <summary>
    /// The client on its own, talking to the stub handler, with no retry or timeout pipeline.
    /// </summary>
    private static PaymentServiceClient Client(StubHttpHandler handler) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("http://payment-service") },
            new Mock<IPaymentInstructionMetrics>().Object,
            NullLogger<PaymentServiceClient>.Instance);

    /// <summary>
    /// The client as registered in production, with the real Polly pipeline (300 ms timeout, short retry delay),
    /// talking to the stub handler.
    /// </summary>
    private static IPaymentServiceClient PipelineClient(StubHttpHandler handler)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new Mock<IPaymentInstructionMetrics>().Object);
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new PaymentServiceOptions
        {
            BaseAddress = new Uri("http://payment-service"),
            AttemptTimeout = TimeSpan.FromMilliseconds(300),
            StatusRetryBaseDelay = TimeSpan.FromMilliseconds(10),
        }));
        services.AddPaymentServiceHttpClient().ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider().GetRequiredService<IPaymentServiceClient>();
    }
}
