using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using MockPaymentService.Behaviour;
using MockPaymentService.Http;
using MockPaymentService.Security;

namespace MockPaymentService.Payments;

/// <summary>
/// The endpoints that stand in for the real Payment Service: submit a payment, look up its status, and cancel it.
/// </summary>
internal static class PaymentEndpoints
{
    private const string LogCategory = "MockPaymentService.Payments";

    /// <summary>
    /// <c>POST /payments</c> and <c>POST /payments/{reference}/cancel</c> need scope <c>payments.submit</c>;
    /// <c>GET /payments/{reference}</c> needs <c>payments.read</c>. Without the scope the caller gets 403.
    /// </summary>
    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Routes.Payments, SubmitAsync).RequireAuthorization(AuthorizationPolicies.SubmitPayments);
        endpoints.MapGet(Routes.PaymentByReference, GetStatus).RequireAuthorization(AuthorizationPolicies.ReadPayments);
        endpoints.MapPost(Routes.PaymentCancel, CancelAsync).RequireAuthorization(AuthorizationPolicies.SubmitPayments);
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

    /// <summary>
    /// 200 if the payment succeeded; 422 otherwise: rejected (with the reason code), or cancelled since (a resend
    /// after a cancel replays the Cancelled result).
    /// </summary>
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
    /// queued; 404 if no payment was ever carried out for this reference; otherwise 200 with Succeeded, Failed or
    /// Cancelled.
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

    /// <summary>
    /// <c>POST /payments/{reference}/cancel</c>: cancels a succeeded payment so our service can replace it with a
    /// corrected one. 503 if a CancelUnavailable behaviour is queued; 404 if no payment was ever carried out for this
    /// reference; otherwise decided under the key's lock by <see cref="CancelUnderLock"/>.
    /// </summary>
    /// <remarks>
    /// Takes the same per-key lock as submissions, so a cancel and a resend of the same key can't interleave.
    /// </remarks>
    private static async Task<Results<Ok<SubmitPaymentResponse>, UnprocessableEntity<SubmitPaymentResponse>, NotFound, ProblemHttpResult>> CancelAsync(
        string reference,
        PaymentLedger ledger,
        BehaviourQueue behaviours,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger(LogCategory);
        logger.LogInformation("Payment cancel requested for {Reference}", reference);

        BehaviourMode mode = behaviours.NextCancelMode();
        if (mode == BehaviourMode.CancelUnavailable)
        {
            logger.LogInformation("Simulating cancel outage for {Reference}", reference);
            return TypedResults.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Payment cancellation is temporarily unavailable.");
        }

        string? idempotencyKey = ledger.FindKeyByReference(reference);
        if (idempotencyKey is null)
        {
            logger.LogInformation("Cancel for {Reference} answered with NotFound: no payment received", reference);
            return TypedResults.NotFound();
        }

        using IDisposable keyLock = await ledger.LockAsync(idempotencyKey, cancellationToken);
        return CancelUnderLock(reference, idempotencyKey, mode, ledger, logger);
    }

    /// <summary>
    /// The cancel decision, made while holding the key's lock: a succeeded payment is cancelled (200) unless a
    /// CancelRefused behaviour was taken (422 <c>CANCEL_NOT_ALLOWED</c>); an already cancelled one answers 200 again;
    /// a rejected one gets 422 <c>PAYMENT_NOT_ACTIVE</c>.
    /// </summary>
    private static Results<Ok<SubmitPaymentResponse>, UnprocessableEntity<SubmitPaymentResponse>, NotFound, ProblemHttpResult> CancelUnderLock(
        string reference,
        string idempotencyKey,
        BehaviourMode mode,
        PaymentLedger ledger,
        ILogger logger)
    {
        PaymentResult? result = ledger.RecordCancelRequest(idempotencyKey)?.Result;
        if (result is null)
        {
            logger.LogInformation("Cancel for {Reference} answered with NotFound: payment cleared", reference);
            return TypedResults.NotFound();
        }

        switch (result.Status)
        {
            case PaymentStatus.Cancelled:
                logger.LogInformation("Cancel for {Reference} answered with Cancelled: already cancelled", reference);
                return TypedResults.Ok(SubmitPaymentResponse.From(result));
            case PaymentStatus.Rejected:
                logger.LogInformation("Cancel for {Reference} refused with {ReasonCode}", reference, ReasonCodes.PaymentNotActive);
                return TypedResults.UnprocessableEntity(SubmitPaymentResponse.CancelRefused(result, ReasonCodes.PaymentNotActive));
            case PaymentStatus.Succeeded when mode == BehaviourMode.CancelRefused:
                logger.LogInformation("Cancel for {Reference} refused with {ReasonCode}", reference, ReasonCodes.CancelNotAllowed);
                return TypedResults.UnprocessableEntity(SubmitPaymentResponse.CancelRefused(result, ReasonCodes.CancelNotAllowed));
            case PaymentStatus.Succeeded:
                PaymentResult cancelled = ledger.RecordCancellation(idempotencyKey);
                logger.LogInformation("Cancel for {Reference} answered with Cancelled: payment {PaymentId} cancelled", reference, cancelled.PaymentId);
                return TypedResults.Ok(SubmitPaymentResponse.From(cancelled));
            default:
                throw new InvalidOperationException($"Unhandled payment status {result.Status}.");
        }
    }
}
