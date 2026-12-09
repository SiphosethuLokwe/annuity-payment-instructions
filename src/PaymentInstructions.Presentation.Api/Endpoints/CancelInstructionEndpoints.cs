using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Application.Service.Models;
using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Presentation.Api.Security;

namespace PaymentInstructions.Presentation.Api.Endpoints;

/// <summary>
/// How an operator corrects an instruction: amounts and bank details can't be amended, so they cancel it here and the
/// corrected activation then creates a new instruction with a new reference. Needs the review scope, which only the
/// operations console client has.
/// </summary>
internal static class CancelInstructionEndpoints
{
    public const string Path = StatusEndpoints.BasePath + "/{id:guid}/cancel";
    private const string LoggerName = "PaymentInstructions.Presentation.Api.Endpoints.CancelInstructionEndpoints";

    /// <summary>Maps <c>POST /api/v1/payment-instructions/{id}/cancel</c>, protected by the <c>ManualReview</c> policy. Called by <c>Program.BuildAsync</c>.</summary>
    public static IEndpointRouteBuilder MapCancelInstructionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(Path, CancelAsync)
            .RequireAuthorization(AuthorizationPolicies.ManualReview)
            .WithName("CancelInstruction")
            .WithTags("Manual review");

        return app;
    }

    /// <summary>
    /// Validates the reason, passes the request to <c>CancelInstructionHandler</c>, and maps its result to HTTP.
    /// </summary>
    /// <remarks>
    /// 200 with the cancelled instruction (Pending or ManualReview); 202 with it in CancelRequested (it was Succeeded,
    /// so the Payment Service must cancel it first: follow the status); 400 without a reason; 404 if the id doesn't
    /// exist; 409 if it can't be cancelled now (Submitting, Unknown, already being cancelled, final), or if it changed
    /// while the cancel was being saved.
    /// </remarks>
    private static async Task<Results<Ok<PaymentInstructionView>, Accepted<PaymentInstructionView>, ProblemHttpResult>> CancelAsync(
        Guid id,
        CancelInstructionRequest request,
        ClaimsPrincipal user,
        CancelInstructionHandler handler,
        IPaymentInstructionReadStore store,
        IPaymentInstructionMetrics metrics,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger(LoggerName);
        logger.LogInformation("Cancel request received for instruction {InstructionId}", id);

        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > ManualReviewEndpoints.MaxReasonLength)
        {
            metrics.RecordCancellation(MetricOutcomes.Rejected);
            logger.LogWarning("Cancel request for instruction {InstructionId} rejected: reason missing or longer than {MaxReasonLength}", id, ManualReviewEndpoints.MaxReasonLength);
            return TypedResults.Problem(title: "The cancel request is not valid.", detail: $"reason is required, at most {ManualReviewEndpoints.MaxReasonLength} characters.", statusCode: StatusCodes.Status400BadRequest);
        }

        CancelInstructionResult result = await handler.CancelAsync(
            new CancelInstructionCommand { InstructionId = id, Reason = request.Reason.Trim(), Actor = ManualReviewEndpoints.Actor(user) },
            cancellationToken);

        return result switch
        {
            CancelInstructionResult.Cancelled => TypedResults.Ok((await store.GetAsync(id, cancellationToken))!),
            CancelInstructionResult.CancelRequested => TypedResults.Accepted(StatusEndpoints.BasePath + "/" + id, (await store.GetAsync(id, cancellationToken))!),
            CancelInstructionResult.NotFound => TypedResults.Problem(title: "Payment instruction not found.", detail: $"No payment instruction with id {id}.", statusCode: StatusCodes.Status404NotFound),
            CancelInstructionResult.NotCancellable => TypedResults.Problem(title: "The instruction can't be cancelled.", detail: "Pending, ManualReview and Succeeded can be cancelled. Submitting and Unknown may already have been paid: wait until they settle. A cancel already in progress, Failed and Cancelled can't be cancelled again.", statusCode: StatusCodes.Status409Conflict),
            CancelInstructionResult.ChangedByAnotherProcess => TypedResults.Problem(title: "The instruction changed meanwhile.", detail: "Read it again and decide on its current state.", statusCode: StatusCodes.Status409Conflict),
            _ => throw new InvalidOperationException($"Unhandled cancel result {result}."),
        };
    }
}

