using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using PaymentInstructions.Application.Constants;

namespace PaymentInstructions.Presentation.Api.Endpoints;

/// <summary>Health endpoints for Docker and Kubernetes. No token needed.</summary>
internal static class HealthEndpoints
{
    /// <summary>"Is the process alive?" Runs no checks at all, so a slow database never gets the container restarted.</summary>
    public const string LivePath = "/health/live";

    /// <summary>"Can it do its work?" Runs the checks tagged ready (the database, and any others tagged the same), so traffic waits until they pass.</summary>
    public const string ReadyPath = "/health/ready";

    /// <summary>Maps both endpoints. Called by <c>Program.BuildAsync</c>.</summary>
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks(LivePath, new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks(ReadyPath, new HealthCheckOptions { Predicate = check => check.Tags.Contains(HealthCheckTags.Ready) }).AllowAnonymous();
        return app;
    }
}
