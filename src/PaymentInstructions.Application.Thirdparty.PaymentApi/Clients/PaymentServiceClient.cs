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
/// <remarks>
/// Used by <c>SubmitDueInstructionsHandler</c> (POST) and <c>ReconcileInstructionsHandler</c> (GET, and POST cancel). It never throws
/// for a Payment Service problem: every result, including network errors, comes back as an outcome the handler
/// turns into a status change. The <c>HttpClient</c> it gets already has the bearer token, retry (GET only),
/// circuit breaker and timeout in its pipeline (<c>PaymentServiceRegistration</c>).
/// </remarks>
internal sealed class PaymentServiceClient(HttpClient http, IPaymentInstructionMetrics metrics, ILogger<PaymentServiceClient> logger) : IPaymentServiceClient
{
    private const string SubmitOperation = "submit";
    private const string StatusOperation = "status";
    private const string CancelOperation = "cancel";

    /// <summary>
    /// Sends <c>POST /payments</c> with the instruction's reference as the <c>Idempotency-Key</c>, and says what
    /// happened: Accepted, Rejected, TransientFailure (not sent, safe to resend) or Unknown (may have been paid).
    /// </summary>
    /// <remarks>
    /// Called by <c>SubmitDueInstructionsHandler</c> after the lease has been renewed and saved. Records the call's
    /// duration and outcome as a metric and logs the outcome.
    /// </remarks>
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

        // Same reference on every attempt for this instruction, so if a request lands twice it is paid once.
        request.Headers.Add(PaymentServiceHeaders.IdempotencyKey, submission.Reference);

        long started = Stopwatch.GetTimestamp();
        SubmissionOutcome outcome = await SendSubmissionAsync(request, cancellationToken);
        metrics.RecordPaymentServiceCall(SubmitOperation, outcome.Kind.ToString(), Stopwatch.GetElapsedTime(started).TotalSeconds);

        LogOutcome(submission.Reference, SubmitOperation, outcome.Kind.ToString(), outcome.Code);
        return outcome;
    }

    /// <summary>
    /// Asks <c>GET /payments/{reference}</c> what happened to an instruction whose outcome we don't know, and says:
    /// Succeeded, Failed, NotFound (never received, safe to resend) or Inconclusive (ask again later).
    /// </summary>
    /// <remarks>
    /// Called by <c>ReconcileInstructionsHandler</c> for instructions in Unknown. A GET changes nothing, so the
    /// pipeline may retry it a couple of times on a transient error before this method sees the result.
    /// </remarks>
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

    /// <summary>
    /// Asks <c>POST /payments/{reference}/cancel</c> to stop a payment, and says: Cancelled, Refused, NotFound or
    /// Inconclusive (try again later).
    /// </summary>
    /// <remarks>
    /// Called by <c>ReconcileInstructionsHandler</c> for CancelRequested instructions. A cancel is idempotent
    /// (cancelling twice leaves it cancelled), so unlike a payment, any unclear answer is simply sent again later.
    /// </remarks>
    public async Task<CancelOutcome> CancelAsync(string reference, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        logger.LogDebug("POST /payments/{InstructionReference}/cancel", reference);

        long started = Stopwatch.GetTimestamp();
        CancelOutcome outcome = await SendCancelAsync(reference, cancellationToken);
        metrics.RecordPaymentServiceCall(CancelOperation, outcome.Kind.ToString(), Stopwatch.GetElapsedTime(started).TotalSeconds);

        LogOutcome(reference, CancelOperation, outcome.Kind.ToString(), outcome.Code);
        return outcome;
    }

    /// <summary>
    /// Sends the POST and turns every exception into an outcome. The question for each one is: could the request
    /// have reached the Payment Service? If not, it's a TransientFailure; if maybe, it's Unknown.
    /// </summary>
    private async Task<SubmissionOutcome> SendSubmissionAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);
            return await ClassifySubmissionAsync(response, cancellationToken);
        }
        catch (TokenAcquisitionException ex)
        {
            // Thrown by BearerTokenHandler before anything left the service: safe to resend.
            logger.LogWarning(ex, "No token for the Payment Service; the request was not sent");
            return Submission(SubmissionOutcomeKind.TransientFailure, PaymentServiceOutcomeCodes.TokenUnavailable);
        }
        catch (BrokenCircuitException)
        {
            // The circuit breaker is open after too many failures, so the call was refused locally: not sent.
            return Submission(SubmissionOutcomeKind.TransientFailure, PaymentServiceOutcomeCodes.CircuitOpen);
        }
        catch (TimeoutRejectedException)
        {
            // We stopped waiting, but the Payment Service may still have processed it: must check, not resend.
            return Submission(SubmissionOutcomeKind.Unknown, PaymentServiceOutcomeCodes.Timeout);
        }
        catch (HttpRequestException ex) when (IsNotSent(ex))
        {
            // No connection was ever made (refused, DNS, TLS), so the request can't have arrived.
            return Submission(SubmissionOutcomeKind.TransientFailure, PaymentServiceOutcomeCodes.ConnectionRefused);
        }
        catch (HttpRequestException ex)
        {
            // The connection broke after it was made: the request may have arrived and been processed.
            logger.LogWarning(ex, "Connection to the Payment Service failed after the request may have been sent");
            return Submission(SubmissionOutcomeKind.Unknown, PaymentServiceOutcomeCodes.ConnectionDropped);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Cancelled, but not by us (our token isn't cancelled): treated as a timeout, so Unknown.
            // If we are shutting down, the exception is not caught and the lease covers the instruction.
            return Submission(SubmissionOutcomeKind.Unknown, PaymentServiceOutcomeCodes.Timeout);
        }
    }

    /// <summary>
    /// Sends the GET and turns every exception into an outcome. Any failure here is simply Inconclusive: a status
    /// check changes nothing, so the worst case is that we ask again later.
    /// </summary>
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

    /// <summary>
    /// Turns the POST's HTTP status code (and body, where needed) into Accepted, Rejected, TransientFailure or
    /// Unknown. This is the table in section 17 of <c>docs/how-it-works.html</c>.
    /// </summary>
    private static async Task<SubmissionOutcome> ClassifySubmissionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        HttpStatusCode status = response.StatusCode;

        // 2xx: the body says whether it was paid. "Succeeded" without a payment id, or a body we can't read,
        // is Unknown: something came back, but not enough to be sure.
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

        // 400/422: the Payment Service refused the instruction itself (for example a closed bank account), and a
        // retry would get the same answer, so Rejected. Except IDEMPOTENCY_KEY_REUSED: it means a request with this
        // reference already exists there with a different body, so something may already have been paid: Unknown.
        if (status is HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest)
        {
            PaymentResponse? body = await ReadAsync(response, cancellationToken);
            return body?.ReasonCode == PaymentServiceOutcomeCodes.IdempotencyKeyReused
                ? Submission(SubmissionOutcomeKind.Unknown, PaymentServiceOutcomeCodes.IdempotencyKeyReused)
                : Submission(SubmissionOutcomeKind.Rejected, body?.ReasonCode ?? PaymentServiceOutcomeCodes.Http(status));
        }

        // 409: with idempotency keys this usually means "a request with this key is still being processed" (the
        // mock never sends it), so the first request may yet succeed: Unknown.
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

        // Any other 4xx (for example 404 or 405): the request was refused as it stands, so Rejected.
        return Submission(SubmissionOutcomeKind.Rejected, PaymentServiceOutcomeCodes.Http(status));
    }

    /// <summary>
    /// Sends the cancel and turns every exception into Inconclusive: whether or not it arrived, asking again is safe.
    /// </summary>
    private async Task<CancelOutcome> SendCancelAsync(string reference, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.PostAsync(PaymentServiceRoutes.Cancel(reference), content: null, cancellationToken);
            return await ClassifyCancelAsync(response, cancellationToken);
        }
        catch (TokenAcquisitionException ex)
        {
            logger.LogWarning(ex, "No token for the Payment Service; cancel not sent");
            return Cancel(CancelOutcomeKind.Inconclusive, PaymentServiceOutcomeCodes.TokenUnavailable);
        }
        catch (BrokenCircuitException)
        {
            return Cancel(CancelOutcomeKind.Inconclusive, PaymentServiceOutcomeCodes.CircuitOpen);
        }
        catch (TimeoutRejectedException)
        {
            return Cancel(CancelOutcomeKind.Inconclusive, PaymentServiceOutcomeCodes.Timeout);
        }
        catch (HttpRequestException ex)
        {
            return Cancel(CancelOutcomeKind.Inconclusive, IsNotSent(ex) ? PaymentServiceOutcomeCodes.ConnectionRefused : PaymentServiceOutcomeCodes.ConnectionDropped);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Cancel(CancelOutcomeKind.Inconclusive, PaymentServiceOutcomeCodes.Timeout);
        }
    }

    /// <summary>
    /// Turns the cancel's response into an outcome. Only a 2xx that says Cancelled counts as done: anything less is
    /// not proof, so it is tried again.
    /// </summary>
    private static async Task<CancelOutcome> ClassifyCancelAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        HttpStatusCode status = response.StatusCode;

        if (response.IsSuccessStatusCode)
        {
            PaymentResponse? body = await ReadAsync(response, cancellationToken);
            return body?.Status == PaymentResponseStatuses.Cancelled
                ? Cancel(CancelOutcomeKind.Cancelled, PaymentServiceOutcomeCodes.Ok)
                : Cancel(CancelOutcomeKind.Inconclusive, PaymentServiceOutcomeCodes.UnreadableResponse);
        }

        // 404: nothing to cancel under this reference.
        if (status == HttpStatusCode.NotFound)
        {
            return Cancel(CancelOutcomeKind.NotLive, PaymentServiceOutcomeCodes.NotFound);
        }

        // 422: it answered. PAYMENT_NOT_ACTIVE means it holds the payment as rejected, so nothing is live; any other
        // reason is a "no" (too late), and asking again would get the same answer. A blank reason gets the HTTP status.
        if (status == HttpStatusCode.UnprocessableEntity)
        {
            PaymentResponse? body = await ReadAsync(response, cancellationToken);
            string code = string.IsNullOrWhiteSpace(body?.ReasonCode) ? PaymentServiceOutcomeCodes.Http(status) : body.ReasonCode.Trim();
            return code == PaymentServiceOutcomeCodes.PaymentNotActive
                ? Cancel(CancelOutcomeKind.NotLive, code)
                : Cancel(CancelOutcomeKind.Refused, code);
        }

        // Anything else (409 still processing, 401, 429, 5xx...) says nothing final about the payment: try again later.
        return Cancel(CancelOutcomeKind.Inconclusive, PaymentServiceOutcomeCodes.Http(status));
    }

    /// <summary>
    /// Turns the GET's response into Succeeded, Failed, NotFound or Inconclusive.
    /// </summary>
    private static async Task<StatusLookup> ClassifyStatusAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        // 404: the Payment Service has never heard of this reference, so our POST never arrived. Safe to resend.
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return Lookup(StatusLookupKind.NotFound, PaymentServiceOutcomeCodes.NotFound);
        }

        // Any other error (401, 503, 500...) tells us nothing about the payment: ask again later.
        if (!response.IsSuccessStatusCode)
        {
            return Lookup(StatusLookupKind.Inconclusive, PaymentServiceOutcomeCodes.Http(response.StatusCode));
        }

        // 2xx: the body has the answer. A status we don't recognise (for example still processing) is kept as the
        // code, upper-cased, and treated as Inconclusive.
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

    /// <summary>Reads the JSON body, or returns null if it isn't valid JSON, so a bad body becomes an outcome, not a crash.</summary>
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

    /// <summary>Shorthand for a submission outcome with no payment id.</summary>
    private static SubmissionOutcome Submission(SubmissionOutcomeKind kind, string code) => new() { Kind = kind, Code = code };

    /// <summary>Shorthand for a status lookup result with no payment id.</summary>
    private static StatusLookup Lookup(StatusLookupKind kind, string code) => new() { Kind = kind, Code = code };

    /// <summary>Shorthand for a cancel outcome.</summary>
    private static CancelOutcome Cancel(CancelOutcomeKind kind, string code) =>
        new() { Kind = kind, Code = code.Length > PaymentServiceOutcomeCodes.MaxCodeLength ? code[..PaymentServiceOutcomeCodes.MaxCodeLength] : code };

    /// <summary>One log line per Payment Service call with its outcome, searchable by the instruction reference.</summary>
    private void LogOutcome(string reference, string operation, string kind, string code) =>
        logger.LogInformation("Payment Service {Operation} for {InstructionReference}: {OutcomeKind} ({OutcomeCode})", operation, reference, kind, code);
}
