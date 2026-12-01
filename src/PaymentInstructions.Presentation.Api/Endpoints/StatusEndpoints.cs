using Microsoft.AspNetCore.Http.HttpResults;
using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Presentation.Api.Security;

namespace PaymentInstructions.Presentation.Api.Endpoints;

/// <summary>Pull access to the latest status, for consumers that do not use the Kafka topic. Read scope only.</summary>
internal static class StatusEndpoints
{
    public const string BasePath = "/api/v1/payment-instructions";

    /// <summary>The most instructions the list endpoint returns for one annuity.</summary>
    public const int MaxListResults = 50;

    /// <summary>
    /// Maps GET by id, GET list by annuity, and GET history, all protected by the <c>StatusRead</c> policy.
    /// Called by <c>Program.BuildAsync</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapStatusEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup(BasePath)
            .RequireAuthorization(AuthorizationPolicies.StatusRead)
            .WithTags("Payment instructions");

        group.MapGet("/{id:guid}", GetAsync).WithName("GetPaymentInstruction");
        group.MapGet("/", ListByAnnuityAsync).WithName("ListPaymentInstructions");
        group.MapGet("/{id:guid}/history", GetHistoryAsync).WithName("GetPaymentInstructionHistory");

        return app;
    }

    /// <summary><c>GET /{id}</c>: one instruction's current state, or 404.</summary>
    private static async Task<Results<Ok<PaymentInstructionView>, ProblemHttpResult>> GetAsync(Guid id, IPaymentInstructionReadStore store, CancellationToken cancellationToken)
    {
        PaymentInstructionView? view = await store.GetAsync(id, cancellationToken);
        return view is null ? NotFound(id) : TypedResults.Ok(view);
    }

    /// <summary><c>GET /?annuityId=</c>: an annuity's instructions, newest first (at most 50). 400 without an annuity id.</summary>
    /// <remarks>An unknown annuity id returns an empty list, not 404.</remarks>
    private static async Task<Results<Ok<IReadOnlyList<PaymentInstructionView>>, ProblemHttpResult>> ListByAnnuityAsync(
        string? annuityId,
        IPaymentInstructionReadStore store,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(annuityId))
        {
            return TypedResults.Problem(title: "annuityId is required.", statusCode: StatusCodes.Status400BadRequest);
        }

        return TypedResults.Ok(await store.ListByAnnuityAsync(annuityId, MaxListResults, cancellationToken));
    }

    /// <summary><c>GET /{id}/history</c>: every status change, oldest first, from the audit table. 404 if the instruction doesn't exist.</summary>
    private static async Task<Results<Ok<IReadOnlyList<StatusHistoryEntry>>, ProblemHttpResult>> GetHistoryAsync(Guid id, IPaymentInstructionReadStore store, CancellationToken cancellationToken)
    {
        IReadOnlyList<StatusHistoryEntry>? history = await store.GetHistoryAsync(id, cancellationToken);
        return history is null ? NotFound(id) : TypedResults.Ok(history);
    }

    /// <summary>The standard 404 problem response (RFC 7807 problem details).</summary>
    private static ProblemHttpResult NotFound(Guid id) =>
        TypedResults.Problem(title: "Payment instruction not found.", detail: $"No payment instruction with id {id}.", statusCode: StatusCodes.Status404NotFound);
}
