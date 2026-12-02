using FluentValidation;
using FluentValidation.Results;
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
    /// <c>POST /payments</c>, in three steps: check the request (400), let <see cref="PaymentSubmissionService"/>
    /// decide what happens, then turn that outcome into the HTTP answer.
    /// </summary>
    private static async Task<Results<Ok<SubmitPaymentResponse>, UnprocessableEntity<SubmitPaymentResponse>, ProblemHttpResult, ValidationProblem>> SubmitAsync(
        [FromHeader(Name = HeaderNames.IdempotencyKey)] string? idempotencyKey,
        SubmitPaymentRequest request,
        IValidator<SubmitPaymentRequest> validator,
        PaymentSubmissionService submissions,
        HttpContext httpContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger(LogCategory);

        // 1. Check the request. Without a usable key a retry could never be recognised, so it is refused.
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > HeaderNames.IdempotencyKeyMaxLength)
        {
            logger.LogInformation("Rejected payment submission: missing or oversized {Header} header", HeaderNames.IdempotencyKey);
            return TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: $"The {HeaderNames.IdempotencyKey} header is required (1-{HeaderNames.IdempotencyKeyMaxLength} characters).");
        }

        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            logger.LogInformation("Rejected payment submission {IdempotencyKey}: invalid body", idempotencyKey);
            return TypedResults.ValidationProblem(validation.ToErrorDictionary());
        }

        // 2. Decide what happens (pay, replay, refuse, or simulate a failure).
        SubmissionOutcome outcome = await submissions.SubmitAsync(idempotencyKey, request, cancellationToken);

        // 3. Outcome to HTTP. This is the only place that knows the status codes.
        switch (outcome)
        {
            case SubmissionOutcome.Completed completed:
                return FromResult(completed.Result);
            case SubmissionOutcome.Replayed replayed:
                httpContext.Response.Headers[HeaderNames.IdempotentReplayed] = HeaderNames.IdempotentReplayedValue;
                return FromResult(replayed.Result);
            case SubmissionOutcome.KeyReused:
                return TypedResults.UnprocessableEntity(SubmitPaymentResponse.KeyReused(request.Reference));
            case SubmissionOutcome.Unavailable:
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "The payment service is temporarily unavailable.");
            default:
                throw new InvalidOperationException($"Unhandled submission outcome {outcome.GetType().Name}.");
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
