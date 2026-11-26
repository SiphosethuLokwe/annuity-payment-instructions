using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using PaymentInstructions.Infrastructure;

namespace PaymentInstructions.Host.Api;

internal static class HealthEndpoints
{
    public const string LivePath = "/health/live";
    public const string ReadyPath = "/health/ready";

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks(LivePath, new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks(ReadyPath, new HealthCheckOptions { Predicate = check => check.Tags.Contains(DependencyInjection.ReadyTag) }).AllowAnonymous();
        return app;
    }
}
