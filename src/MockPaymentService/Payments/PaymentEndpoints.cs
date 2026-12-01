using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using MockPaymentService.Behaviour;
using MockPaymentService.Http;
using MockPaymentService.Security;

namespace MockPaymentService.Payments;

/// <summary>
/// The two endpoints that stand in for the real Payment Service: submit a payment, and look up its status.
/// </summary>
internal static class PaymentEndpoints
{
    private const string LogCategory = "MockPaymentService.Payments";

    /// <summary>
    /// <c>POST /payments</c> needs scope <c>payments.submit</c>; <c>GET /payments/{reference}</c> needs
    /// <c>payments.read</c>. Without the scope the caller gets 403.
    /// </summary>
    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Routes.Payments, SubmitAsync).RequireAuthorization(AuthorizationPolicies.SubmitPayments);
        endpoints.MapGet(Routes.PaymentByReference, GetStatus).RequireAuthorization(AuthorizationPolicies.ReadPayments);
        return endpoints;
    }

    /// <summary>
    /// <c>POST /payments</c>. Checks the <c>Idempotency-Key</c> header (400 if missing or over 128 characters)
    /// and the body (400 with the field errors), then hands over to <see cref="PaymentSubmissionService"/> and
    /// turns its outcome into an HTTP response.
    /// </summary>
    private static async Task<Results<Ok<SubmitPaymentResponse>, UnprocessableEntity<SubmitPaymentResponse>, ProblemHttpResult, ValidationProblem>> SubmitAsync(
        [FromHeader(Name = HeaderNames.IdempotencyKey)] string? idempotencyKey,
        SubmitPaymentRequest request,
        PaymentSubmissionService submissions,
        HttpContext httpContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger(LogCategory);
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > SubmitPaymentRequestValidator.MaxIdempotencyKeyLength)
        {
            logger.LogInformation("Rejected payment submission: missing or oversized {Header} header", HeaderNames.IdempotencyKey);
            return TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: $"The {HeaderNames.IdempotencyKey} header is required (1-{SubmitPaymentRequestValidator.MaxIdempotencyKeyLength} characters).");
        }

        IReadOnlyDictionary<string, string[]> errors = SubmitPaymentRequestValidator.Validate(request);
        if (errors.Count > 0)
        {
            logger.LogInformation("Rejected payment submission {IdempotencyKey}: invalid body", idempotencyKey);
            return TypedResults.ValidationProblem(errors);
        }

        SubmissionOutcome outcome = await submissions.SubmitAsync(idempotencyKey, request, cancellationToken);
        return ToHttpResult(outcome, request, httpContext);
    }

    /// <summary>
    /// Outcome to HTTP: Unavailable is 503; KeyReused is 422 with <c>IDEMPOTENCY_KEY_REUSED</c>; Replayed is the
    /// stored result plus <c>Idempotent-Replayed: true</c>; Completed is the new result.
    /// </summary>
    private static Results<Ok<SubmitPaymentResponse>, UnprocessableEntity<SubmitPaymentResponse>, ProblemHttpResult, ValidationProblem> ToHttpResult(
        SubmissionOutcome outcome,
        SubmitPaymentRequest request,
        HttpContext httpContext)
    {
        switch (outcome.Kind)
        {
            case SubmissionKind.Unavailable:
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "The payment service is temporarily unavailable.");
            case SubmissionKind.KeyReused:
                return TypedResults.UnprocessableEntity(SubmitPaymentResponse.KeyReused(request.Reference));
            case SubmissionKind.Replayed:
                httpContext.Response.Headers[HeaderNames.IdempotentReplayed] = HeaderNames.IdempotentReplayedValue;
                return FromResult(outcome.Result!);
            case SubmissionKind.Completed:
                return FromResult(outcome.Result!);
            default:
                throw new InvalidOperationException($"Unhandled submission outcome {outcome.Kind}.");
        }
    }

    /// <summary>200 if the payment succeeded; 422 with the reason code if it was rejected.</summary>
    private static Results<Ok<SubmitPaymentResponse>, UnprocessableEntity<SubmitPaymentResponse>, ProblemHttpResult, ValidationProblem> FromResult(
        PaymentResult result)
    {
        SubmitPaymentResponse response = SubmitPaymentResponse.From(result);
        return result.Status == PaymentStatus.Succeeded
            ? TypedResults.Ok(response)
            : TypedResults.UnprocessableEntity(response);
    }

    /// <summary>
    /// <c>GET /payments/{reference}</c>: what happened to a payment. 503 if a StatusUnavailable behaviour is
    /// queued; 404 if no payment was ever carried out for this reference; otherwise 200 with Succeeded or Failed.
    /// </summary>
    /// <remarks>
    /// Our reconciliation job calls this after a timeout. The 404 is what tells it a resend is safe: a request that
    /// only ever got 503 (Unavailable or Slow) leaves no payment behind, so it also gets 404.
    /// </remarks>
    private static Results<Ok<PaymentStatusResponse>, NotFound, ProblemHttpResult> GetStatus(
        string reference,
        PaymentLedger ledger,
        BehaviourQueue behaviours,
        ILoggerFactory loggerFactory)
    {
        ILogger logger = loggerFactory.CreateLogger(LogCategory);
        logger.LogInformation("Payment status requested for {Reference}", reference);
        if (behaviours.TryTakeStatusUnavailable())
        {
            logger.LogInformation("Simulating status lookup outage for {Reference}", reference);
            return TypedResults.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "The payment status lookup is temporarily unavailable.");
        }

        PaymentResult? result = ledger.FindByReference(reference);
        if (result is null)
        {
            logger.LogInformation("No payment received for {Reference}", reference);
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(PaymentStatusResponse.From(result));
    }
}
