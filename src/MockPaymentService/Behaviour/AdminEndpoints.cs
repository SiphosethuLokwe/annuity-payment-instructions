using Microsoft.AspNetCore.Http.HttpResults;
using MockPaymentService.Http;
using MockPaymentService.Payments;

namespace MockPaymentService.Behaviour;

// Test-double controls. Anonymous on purpose: the mock only simulates the external Payment
// Service's failures, runs on the internal demo network, and is never deployed to production.
internal static class AdminEndpoints
{
    private const string CountErrorKey = "count";

    /// <summary>
    /// Maps the control endpoints that tests and demos use to script failures and to see what the mock received.
    /// </summary>
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Routes.AdminBehaviour, EnqueueBehaviour).AllowAnonymous();
        endpoints.MapDelete(Routes.AdminBehaviour, ClearBehaviour).AllowAnonymous();
        endpoints.MapGet(Routes.AdminPayments, ListPayments).AllowAnonymous();
        endpoints.MapDelete(Routes.AdminPayments, ClearPayments).AllowAnonymous();
        return endpoints;
    }

    /// <summary>
    /// <c>POST /admin/behaviour</c>: queue how the next <c>count</c> requests should behave, for example
    /// <c>{ "mode": "process-then-timeout" }</c>. Returns 204, or 400 if count is not between 1 and 1000.
    /// </summary>
    private static Results<NoContent, ValidationProblem> EnqueueBehaviour(
        EnqueueBehaviourRequest request,
        BehaviourQueue behaviours,
        ILogger<BehaviourQueue> logger)
    {
        logger.LogInformation("Enqueue behaviour {Mode} x{Count}", request.Mode, request.Count);
        if (request.Count is < 1 or > EnqueueBehaviourRequest.MaxCount)
        {
            logger.LogInformation("Rejected behaviour request: count {Count} out of range", request.Count);
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [CountErrorKey] = [$"Count must be between 1 and {EnqueueBehaviourRequest.MaxCount}."],
            });
        }

        behaviours.Enqueue(request.Mode, request.Count);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// <c>DELETE /admin/behaviour</c>: drops everything queued, so every request succeeds again. Used to reset
    /// between tests.
    /// </summary>
    private static NoContent ClearBehaviour(BehaviourQueue behaviours, ILogger<BehaviourQueue> logger)
    {
        logger.LogInformation("Clearing behaviour queue");
        behaviours.Clear();
        return TypedResults.NoContent();
    }

    /// <summary>
    /// <c>GET /admin/payments</c>: everything the mock has received, one row per idempotency key, with how many
    /// requests arrived and how many times the payment was actually carried out. This is how a test proves
    /// "two requests, one payment".
    /// </summary>
    private static Ok<IReadOnlyList<AdminPaymentView>> ListPayments(PaymentLedger ledger)
    {
        IReadOnlyList<AdminPaymentView> payments = [.. ledger.Snapshot().Select(AdminPaymentView.From)];
        return TypedResults.Ok(payments);
    }

    /// <summary><c>DELETE /admin/payments</c>: forgets every payment. Used to reset between tests.</summary>
    private static NoContent ClearPayments(PaymentLedger ledger, ILogger<PaymentLedger> logger)
    {
        logger.LogInformation("Clearing payment ledger");
        ledger.Clear();
        return TypedResults.NoContent();
    }
}
