using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Microsoft.Extensions.Http;
using PaymentInstructions.Application.Authentication.Exceptions;
using PaymentInstructions.Application.Authentication.Interfaces;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Clients;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Extensions;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Interfaces;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.UnitTests.Support;

namespace PaymentInstructions.UnitTests.Application.Thirdparty.PaymentApi.Clients;

/// <summary>
/// Unit tests for <c>PaymentClient</c>: how each Payment Service response is classified. This is the heart of
/// "never pay twice".
/// </summary>
/// <remarks>
/// Three buckets: definitely not processed, so safe to retry (TransientFailure); definitely refused (Rejected); and
/// could have been processed, so check before doing anything (Unknown). Some tests go through the real Polly pipeline
/// to prove the POST is never retried automatically while the read-only GET is.
/// </remarks>
public sealed class PaymentClientTests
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
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.OK);
        Mock<IAuthenticationClient> authentication = new();
        authentication.Setup(a => a.GetBearerTokenAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new TokenAcquisitionException("idp down"));

        SubmissionOutcome outcome = await Client(handler, authentication.Object).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.TransientFailure, outcome.Kind);
        Assert.Equal(PaymentServiceOutcomeCodes.TokenUnavailable, outcome.Code);
        Assert.Empty(handler.Requests);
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
    /// The Payment Service answered and said no (too late, or nothing live to cancel): a clear refusal, with its reason.
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    [InlineData(HttpStatusCode.Conflict)]
    public async Task CancelAsync_Refused_ReturnsTheReason(HttpStatusCode status)
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(status, """{"reference":"P-12345","status":"Succeeded","reasonCode":"CANCEL_NOT_ALLOWED"}""");

        CancelOutcome outcome = await Client(handler).CancelAsync("P-12345", CancellationToken.None);

        Assert.Equal(CancelOutcomeKind.Refused, outcome.Kind);
        Assert.Equal("CANCEL_NOT_ALLOWED", outcome.Code);
    }

    [Fact]
    public async Task CancelAsync_NotFound_MeansThePaymentServiceHasNoSuchPayment()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.NotFound);

        CancelOutcome outcome = await Client(handler).CancelAsync("P-12345", CancellationToken.None);

        Assert.Equal(CancelOutcomeKind.NotFound, outcome.Kind);
    }

    /// <summary>
    /// No clear answer: try again later. Safe, because cancelling twice leaves it cancelled. A 200 that doesn't say
    /// Cancelled isn't proof either.
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}")]
    [InlineData(HttpStatusCode.GatewayTimeout, "{}")]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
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
    /// Every exception from a call is logged as an error with the exception attached, for submit, status and cancel,
    /// even though it is turned into an outcome instead of being thrown.
    /// </summary>
    [Theory]
    [InlineData("submit")]
    [InlineData("status")]
    [InlineData("cancel")]
    public async Task EveryCall_WhenItThrows_LogsAnErrorWithTheException(string operation)
    {
        TaskCanceledException timeout = new("timed out");
        StubHttpHandler handler = new StubHttpHandler().Throw(timeout);
        Mock<ILogger<PaymentClient>> logger = new();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        PaymentClient client = new(
            new StubResilientHttpClientFactory(handler, new Uri("http://payment-service")),
            StaticToken(),
            new Mock<IPaymentInstructionMetrics>().Object,
            logger.Object);

        _ = operation switch
        {
            "submit" => (object)await client.SubmitAsync(Submission, CancellationToken.None),
            "status" => await client.GetStatusAsync("P-12345", CancellationToken.None),
            _ => await client.CancelAsync("P-12345", CancellationToken.None),
        };

        logger.Verify(
            l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), timeout, It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    /// <summary>
    /// Every request carries the bearer token from the authentication client.
    /// </summary>
    [Fact]
    public async Task SubmitAsync_SendsTheBearerToken()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.OK, """{"paymentId":"PAY-889","reference":"P-12345","status":"Succeeded"}""");

        await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal("Bearer test-token", Assert.Single(handler.Requests).Headers.Authorization?.ToString());
    }

    /// <summary>
    /// The factory hands every caller the same client.
    /// </summary>
    [Fact]
    public void Create_CalledTwice_ReturnsTheSameClient()
    {
        IPaymentClientFactory factory = Services(new StubHttpHandler()).GetRequiredService<IPaymentClientFactory>();

        Assert.Same(factory.Create(), factory.Create());
    }

    /// <summary>
    /// The client on its own, talking to the stub handler, with no retry or timeout pipeline.
    /// </summary>
    private static PaymentClient Client(StubHttpHandler handler, IAuthenticationClient? authentication = null) =>
        new(
            new StubResilientHttpClientFactory(handler, new Uri("http://payment-service")),
            authentication ?? StaticToken(),
            new Mock<IPaymentInstructionMetrics>().Object,
            NullLogger<PaymentClient>.Instance);

    /// <summary>
    /// The client as registered in production (factory, named resilient client, real Polly pipeline with a 300 ms
    /// timeout and short retry delay), talking to the stub handler.
    /// </summary>
    private static IPaymentClient PipelineClient(StubHttpHandler handler) =>
        Services(handler).GetRequiredService<IPaymentClientFactory>().Create();

    private static ServiceProvider Services(StubHttpHandler handler)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new Mock<IPaymentInstructionMetrics>().Object);
        services.AddSingleton(StaticToken());
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new PaymentServiceOptions
        {
            BaseAddress = new Uri("http://payment-service"),
            AttemptTimeout = TimeSpan.FromMilliseconds(300),
            StatusRetryBaseDelay = TimeSpan.FromMilliseconds(10),
        }));
        services.AddPaymentClientWithoutOptions();
        services.Configure<HttpClientFactoryOptions>(PaymentClientConstants.HttpClientName, options =>
            options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = handler));
        return services.BuildServiceProvider();
    }

    private static IAuthenticationClient StaticToken()
    {
        Mock<IAuthenticationClient> authentication = new();
        authentication.Setup(a => a.GetBearerTokenAsync(It.IsAny<CancellationToken>())).ReturnsAsync("test-token");
        return authentication.Object;
    }
}
