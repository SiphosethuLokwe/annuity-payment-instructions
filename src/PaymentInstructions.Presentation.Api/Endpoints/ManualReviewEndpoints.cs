using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Application.Service.Models;
using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Presentation.Api.Security;

namespace PaymentInstructions.Presentation.Api.Endpoints;

/// <summary>
/// The way out of ManualReview: an operator records what they found (resend, confirmed paid, or cancel). Needs the
/// review scope, which only the operations console client has. The decision goes through the state machine, so it
/// gets an audit row with the operator as actor and a status event, like every other change.
/// </summary>
internal static class ManualReviewEndpoints
{
    public const string Path = StatusEndpoints.BasePath + "/{id:guid}/review";
    public const int MaxReasonLength = 250;
    public const int MaxExternalPaymentIdLength = 100;

    private const string ActorPrefix = "operator:";

    /// <summary>Keycloak's "authorized party": the client id the token was issued to.</summary>
    private const string ClientIdClaim = "azp";
    private const string SubjectClaim = "sub";
    private const string UnknownCaller = "unknown";
    private const int MaxActorLength = 100;

    /// <summary>Maps <c>POST /api/v1/payment-instructions/{id}/review</c>, protected by the <c>ManualReview</c> policy. Called by <c>Program.BuildAsync</c>.</summary>
    public static IEndpointRouteBuilder MapManualReviewEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(Path, ResolveAsync)
            .RequireAuthorization(AuthorizationPolicies.ManualReview)
            .WithName("ResolveManualReview")
            .WithTags("Manual review");

        return app;
    }

    /// <summary>
    /// Validates the request, passes the decision to <c>ResolveManualReviewHandler</c>, and maps its result to HTTP.
    /// </summary>
    /// <remarks>
    /// 200 with the updated instruction; 400 if the request is invalid; 404 if the id doesn't exist; 409 if the
    /// instruction isn't in ManualReview, or if it changed while the decision was being saved (row version), in which
    /// case the operator should read it again and decide on its current state.
    /// </remarks>
    private static async Task<Results<Ok<PaymentInstructionView>, ProblemHttpResult>> ResolveAsync(
        Guid id,
        ManualReviewRequest request,
        ClaimsPrincipal user,
        ResolveManualReviewHandler handler,
        IPaymentInstructionReadStore store,
        CancellationToken cancellationToken)
    {
        if (Validate(request) is { } problem)
        {
            return TypedResults.Problem(title: "The review decision is not valid.", detail: problem, statusCode: StatusCodes.Status400BadRequest);
        }

        ManualReviewResult result = await handler.ResolveAsync(
            new ResolveManualReviewCommand
            {
                InstructionId = id,
                Decision = Enum.Parse<ReviewDecision>(request.Decision!, ignoreCase: true),
                Reason = request.Reason!.Trim(),
                ExternalPaymentId = request.ExternalPaymentId?.Trim(),
                Actor = Actor(user),
            },
            cancellationToken);

        return result switch
        {
            ManualReviewResult.Resolved => TypedResults.Ok((await store.GetAsync(id, cancellationToken))!),
            ManualReviewResult.NotFound => TypedResults.Problem(title: "Payment instruction not found.", detail: $"No payment instruction with id {id}.", statusCode: StatusCodes.Status404NotFound),
            ManualReviewResult.NotInManualReview => TypedResults.Problem(title: "The instruction is not in ManualReview.", detail: "Only an instruction in ManualReview can be resolved.", statusCode: StatusCodes.Status409Conflict),
            ManualReviewResult.ChangedByAnotherProcess => TypedResults.Problem(title: "The instruction changed meanwhile.", detail: "Read it again and decide on its current state.", statusCode: StatusCodes.Status409Conflict),
            _ => throw new InvalidOperationException($"Unhandled manual review result {result}."),
        };
    }

    /// <summary>Returns the first problem with the request as a message, or null if it's valid.</summary>
    /// <remarks>A decision is required (by name), a reason is required, and MarkSucceeded also needs the provider's payment id.</remarks>
    private static string? Validate(ManualReviewRequest request)
    {
        // Names only: Enum.TryParse would also accept "2", and a number in an audit trail decision is a trap.
        string[] decisions = Enum.GetNames<ReviewDecision>();
        if (request.Decision is null || !decisions.Contains(request.Decision, StringComparer.OrdinalIgnoreCase))
        {
            return $"decision must be one of: {string.Join(", ", decisions)}.";
        }

        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > MaxReasonLength)
        {
            return $"reason is required, at most {MaxReasonLength} characters.";
        }

        bool marksSucceeded = string.Equals(request.Decision, nameof(ReviewDecision.MarkSucceeded), StringComparison.OrdinalIgnoreCase);
        if (marksSucceeded && (string.IsNullOrWhiteSpace(request.ExternalPaymentId) || request.ExternalPaymentId.Trim().Length > MaxExternalPaymentIdLength))
        {
            return $"externalPaymentId is required for MarkSucceeded, at most {MaxExternalPaymentIdLength} characters.";
        }

        return null;
    }

    /// <summary>
    /// Who made the decision, for the audit row: <c>operator:</c> plus the client id from the token (or the subject if
    /// there's no client id), cut to the column length.
    /// </summary>
    /// <remarks>Taken from the token, never from the request body, so a caller can't record a decision in someone else's name.</remarks>
    internal static string Actor(ClaimsPrincipal user)
    {
        string caller = user.FindFirst(ClientIdClaim)?.Value ?? user.FindFirst(SubjectClaim)?.Value ?? UnknownCaller;
        string actor = ActorPrefix + caller;
        return actor.Length > MaxActorLength ? actor[..MaxActorLength] : actor;
    }
}
