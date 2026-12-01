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

public sealed class PaymentServiceClientTests
{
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

    [Fact]
    public async Task SubmitAsync_IdempotencyKeyReusedWithADifferentBody_IsUnknownNotRejected()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.UnprocessableEntity, """{"reference":"P-12345","status":"Rejected","reasonCode":"IDEMPOTENCY_KEY_REUSED"}""");

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.Unknown, outcome.Kind);
    }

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

    [Fact]
    public async Task SubmitAsync_Conflict_IsUnknownSoItIsCheckedFirst()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.Conflict);

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.Unknown, outcome.Kind);
    }

    [Fact]
    public async Task SubmitAsync_ConnectionRefused_IsTransientBecauseNothingWasSent()
    {
        StubHttpHandler handler = new StubHttpHandler().Throw(new HttpRequestException(HttpRequestError.ConnectionError, "refused"));

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.TransientFailure, outcome.Kind);
        Assert.Equal(PaymentServiceOutcomeCodes.ConnectionRefused, outcome.Code);
    }

    [Fact]
    public async Task SubmitAsync_ConnectionDroppedAfterSending_IsUnknown()
    {
        StubHttpHandler handler = new StubHttpHandler().Throw(new HttpRequestException(HttpRequestError.ResponseEnded, "dropped"));

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.Unknown, outcome.Kind);
        Assert.Equal(PaymentServiceOutcomeCodes.ConnectionDropped, outcome.Code);
    }

    [Fact]
    public async Task SubmitAsync_TokenUnavailable_IsTransientBecauseNothingWasSent()
    {
        StubHttpHandler handler = new StubHttpHandler().Throw(new TokenAcquisitionException("idp down"));

        SubmissionOutcome outcome = await Client(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.TransientFailure, outcome.Kind);
        Assert.Equal(PaymentServiceOutcomeCodes.TokenUnavailable, outcome.Code);
    }

    [Fact]
    public async Task SubmitAsync_ThroughTheResiliencePipeline_TimeoutIsUnknownAndThePostIsNeverRetried()
    {
        StubHttpHandler handler = new StubHttpHandler().Hang().Respond(HttpStatusCode.OK);

        SubmissionOutcome outcome = await PipelineClient(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.Unknown, outcome.Kind);
        Assert.Equal(PaymentServiceOutcomeCodes.Timeout, outcome.Code);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task SubmitAsync_ThroughTheResiliencePipeline_ServerErrorIsNotRetriedInProcess()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.ServiceUnavailable).Respond(HttpStatusCode.OK);

        SubmissionOutcome outcome = await PipelineClient(handler).SubmitAsync(Submission, CancellationToken.None);

        Assert.Equal(SubmissionOutcomeKind.TransientFailure, outcome.Kind);
        Assert.Single(handler.Requests);
    }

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

    [Fact]
    public async Task GetStatusAsync_StillProcessing_IsInconclusive()
    {
        StubHttpHandler handler = new StubHttpHandler().Respond(HttpStatusCode.OK, """{"reference":"P-12345","status":"Processing"}""");

        StatusLookup lookup = await Client(handler).GetStatusAsync("P-12345", CancellationToken.None);

        Assert.Equal(StatusLookupKind.Inconclusive, lookup.Kind);
    }

    private static PaymentServiceClient Client(StubHttpHandler handler) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("http://payment-service") },
            new Mock<IPaymentInstructionMetrics>().Object,
            NullLogger<PaymentServiceClient>.Instance);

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
