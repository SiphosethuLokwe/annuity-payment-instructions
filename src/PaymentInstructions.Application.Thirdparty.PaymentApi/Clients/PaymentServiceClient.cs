using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PaymentInstructions.Application.Authentication.Exceptions;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Models;
using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Clients;

/// <summary>
/// Calls the external Payment Service and classifies every outcome. The rule that matters: an outcome that
/// might mean "processed" (timeout, dropped connection, 409, and any 5xx except 503) is Unknown, never a
/// failure, so nothing is resent before the status has been checked.
/// </summary>
internal sealed class PaymentServiceClient(HttpClient http, IPaymentInstructionMetrics metrics, ILogger<PaymentServiceClient> logger) : IPaymentServiceClient
{
    private const string SubmitOperation = "submit";
    private const string StatusOperation = "status";

    public async Task<SubmissionOutcome> SubmitAsync(PaymentSubmission submission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(submission);
        logger.LogDebug("POST /payments for {InstructionReference}", submission.Reference);

        using HttpRequestMessage request = new(HttpMethod.Post, PaymentServiceRoutes.Payments)
        {
            Content = JsonContent.Create(new SubmitPaymentRequest
            {
                Reference = submission.Reference,
                AnnuityId = submission.AnnuityId,
                Amount = submission.Amount,
                Currency = submission.Currency,
                Frequency = submission.Frequency,
                PaymentDay = submission.PaymentDay,
                BankAccountId = submission.BankAccountId,
            }),
        };
        request.Headers.Add(PaymentServiceHeaders.IdempotencyKey, submission.Reference);

        long started = Stopwatch.GetTimestamp();
        SubmissionOutcome outcome = await SendSubmissionAsync(request, cancellationToken);
        metrics.RecordPaymentServiceCall(SubmitOperation, outcome.Kind.ToString(), Stopwatch.GetElapsedTime(started).TotalSeconds);

        LogOutcome(submission.Reference, SubmitOperation, outcome.Kind.ToString(), outcome.Code);
        return outcome;
    }

    public async Task<StatusLookup> GetStatusAsync(string reference, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        logger.LogDebug("GET /payments/{InstructionReference}", reference);

        long started = Stopwatch.GetTimestamp();
        StatusLookup lookup = await SendStatusAsync(reference, cancellationToken);
        metrics.RecordPaymentServiceCall(StatusOperation, lookup.Kind.ToString(), Stopwatch.GetElapsedTime(started).TotalSeconds);

        LogOutcome(reference, StatusOperation, lookup.Kind.ToString(), lookup.Code);
        return lookup;
    }

    private async Task<SubmissionOutcome> SendSubmissionAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);
            return await ClassifySubmissionAsync(response, cancellationToken);
        }
        catch (TokenAcquisitionException ex)
        {
            logger.LogWarning(ex, "No token for the Payment Service; the request was not sent");
            return Submission(SubmissionOutcomeKind.TransientFailure, PaymentServiceOutcomeCodes.TokenUnavailable);
        }
        catch (BrokenCircuitException)
        {
            return Submission(SubmissionOutcomeKind.TransientFailure, PaymentServiceOutcomeCodes.CircuitOpen);
        }
        catch (TimeoutRejectedException)
        {
            return Submission(SubmissionOutcomeKind.Unknown, PaymentServiceOutcomeCodes.Timeout);
        }
        catch (HttpRequestException ex) when (IsNotSent(ex))
        {
            return Submission(SubmissionOutcomeKind.TransientFailure, PaymentServiceOutcomeCodes.ConnectionRefused);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Connection to the Payment Service failed after the request may have been sent");
            return Submission(SubmissionOutcomeKind.Unknown, PaymentServiceOutcomeCodes.ConnectionDropped);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Submission(SubmissionOutcomeKind.Unknown, PaymentServiceOutcomeCodes.Timeout);
        }
    }

    private async Task<StatusLookup> SendStatusAsync(string reference, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(PaymentServiceRoutes.Payment(reference), cancellationToken);
            return await ClassifyStatusAsync(response, cancellationToken);
        }
        catch (TokenAcquisitionException ex)
        {
            logger.LogWarning(ex, "No token for the Payment Service; status not checked");
            return Lookup(StatusLookupKind.Inconclusive, PaymentServiceOutcomeCodes.TokenUnavailable);
        }
        catch (BrokenCircuitException)
        {
            return Lookup(StatusLookupKind.Inconclusive, PaymentServiceOutcomeCodes.CircuitOpen);
        }
        catch (TimeoutRejectedException)
        {
            return Lookup(StatusLookupKind.Inconclusive, PaymentServiceOutcomeCodes.Timeout);
        }
        catch (HttpRequestException ex)
        {
            return Lookup(StatusLookupKind.Inconclusive, IsNotSent(ex) ? PaymentServiceOutcomeCodes.ConnectionRefused : PaymentServiceOutcomeCodes.ConnectionDropped);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Lookup(StatusLookupKind.Inconclusive, PaymentServiceOutcomeCodes.Timeout);
        }
    }

    private static async Task<SubmissionOutcome> ClassifySubmissionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        HttpStatusCode status = response.StatusCode;

        if (response.IsSuccessStatusCode)
        {
            PaymentResponse? body = await ReadAsync(response, cancellationToken);
            return body?.Status switch
            {
                PaymentResponseStatuses.Succeeded when !string.IsNullOrWhiteSpace(body.PaymentId) =>
                    new SubmissionOutcome { Kind = SubmissionOutcomeKind.Accepted, ExternalPaymentId = body.PaymentId, Code = PaymentServiceOutcomeCodes.Ok },
                PaymentResponseStatuses.Failed or PaymentResponseStatuses.Rejected =>
                    Submission(SubmissionOutcomeKind.Rejected, body.ReasonCode ?? PaymentServiceOutcomeCodes.Http(status)),
                _ => Submission(SubmissionOutcomeKind.Unknown, PaymentServiceOutcomeCodes.UnreadableResponse),
            };
        }

        if (status is HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest)
        {
            PaymentResponse? body = await ReadAsync(response, cancellationToken);
            return body?.ReasonCode == PaymentServiceOutcomeCodes.IdempotencyKeyReused
                ? Submission(SubmissionOutcomeKind.Unknown, PaymentServiceOutcomeCodes.IdempotencyKeyReused)
                : Submission(SubmissionOutcomeKind.Rejected, body?.ReasonCode ?? PaymentServiceOutcomeCodes.Http(status));
        }

        if (status == HttpStatusCode.Conflict)
        {
            return Submission(SubmissionOutcomeKind.Unknown, PaymentServiceOutcomeCodes.Http(status));
        }

        // Not processed: our token was refused, we were throttled, the server gave up waiting for our request,
        // or the service said it is unavailable (503 is refused before any work starts). Resending later is safe.
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.RequestTimeout
            or HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
        {
            return Submission(SubmissionOutcomeKind.TransientFailure, PaymentServiceOutcomeCodes.Http(status));
        }

        // Any other 5xx can arrive after the payment was made: a 504 from a proxy that stopped waiting while the
        // service carried on, a 502 when the service crashed after saving, a 500 thrown after the commit. So the
        // status is checked before anything is resent.
        if ((int)status >= 500)
        {
            return Submission(SubmissionOutcomeKind.Unknown, PaymentServiceOutcomeCodes.Http(status));
        }

        return Submission(SubmissionOutcomeKind.Rejected, PaymentServiceOutcomeCodes.Http(status));
    }

    private static async Task<StatusLookup> ClassifyStatusAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return Lookup(StatusLookupKind.NotFound, PaymentServiceOutcomeCodes.NotFound);
        }

        if (!response.IsSuccessStatusCode)
        {
            return Lookup(StatusLookupKind.Inconclusive, PaymentServiceOutcomeCodes.Http(response.StatusCode));
        }

        PaymentResponse? body = await ReadAsync(response, cancellationToken);
        return body?.Status switch
        {
            PaymentResponseStatuses.Succeeded when !string.IsNullOrWhiteSpace(body.PaymentId) =>
                new StatusLookup { Kind = StatusLookupKind.Succeeded, ExternalPaymentId = body.PaymentId, Code = PaymentServiceOutcomeCodes.Ok },
            PaymentResponseStatuses.Failed or PaymentResponseStatuses.Rejected =>
                Lookup(StatusLookupKind.Failed, body.ReasonCode ?? PaymentServiceOutcomeCodes.Http(response.StatusCode)),
            null => Lookup(StatusLookupKind.Inconclusive, PaymentServiceOutcomeCodes.UnreadableResponse),
            _ => Lookup(StatusLookupKind.Inconclusive, body.Status.ToUpperInvariant()),
        };
    }

    private static async Task<PaymentResponse?> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<PaymentResponse>(cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The connection was never established, so the request cannot have reached the service.</summary>
    private static bool IsNotSent(HttpRequestException exception) =>
        exception.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError or HttpRequestError.SecureConnectionError;

    private static SubmissionOutcome Submission(SubmissionOutcomeKind kind, string code) => new() { Kind = kind, Code = code };

    private static StatusLookup Lookup(StatusLookupKind kind, string code) => new() { Kind = kind, Code = code };

    private void LogOutcome(string reference, string operation, string kind, string code) =>
        logger.LogInformation("Payment Service {Operation} for {InstructionReference}: {OutcomeKind} ({OutcomeCode})", operation, reference, kind, code);
}
