using Microsoft.AspNetCore.Http.HttpResults;
using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Presentation.Api.Security;

namespace PaymentInstructions.Presentation.Api.Endpoints;

/// <summary>Pull access to the latest status, for consumers that do not use the Kafka topic. Read scope only.</summary>
internal static class StatusEndpoints
{
    public const string BasePath = "/api/v1/payment-instructions";
    public const int MaxListResults = 50;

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

    private static async Task<Results<Ok<PaymentInstructionView>, ProblemHttpResult>> GetAsync(Guid id, IPaymentInstructionReadStore store, CancellationToken cancellationToken)
    {
        PaymentInstructionView? view = await store.GetAsync(id, cancellationToken);
        return view is null ? NotFound(id) : TypedResults.Ok(view);
    }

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

    private static async Task<Results<Ok<IReadOnlyList<StatusHistoryEntry>>, ProblemHttpResult>> GetHistoryAsync(Guid id, IPaymentInstructionReadStore store, CancellationToken cancellationToken)
    {
        IReadOnlyList<StatusHistoryEntry>? history = await store.GetHistoryAsync(id, cancellationToken);
        return history is null ? NotFound(id) : TypedResults.Ok(history);
    }

    private static ProblemHttpResult NotFound(Guid id) =>
        TypedResults.Problem(title: "Payment instruction not found.", detail: $"No payment instruction with id {id}.", statusCode: StatusCodes.Status404NotFound);
}
