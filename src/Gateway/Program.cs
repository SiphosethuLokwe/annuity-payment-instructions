using Gateway.RateLimiting;
using Gateway.Security;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace Gateway;

// A named class (not top-level statements) so a test project referencing more than one web app
// can tell the Program types apart in WebApplicationFactory<TEntryPoint>.
public sealed class Program
{
    private const string ReverseProxySectionName = "ReverseProxy";
    private const string HealthLiveRoute = "/health/live";

    /// <summary>Never created; only the static methods are used.</summary>
    private Program()
    {
    }

    /// <summary>Entry point: builds the gateway and runs it until the process is stopped.</summary>
    public static void Main(string[] args)
    {
        WebApplication app = Build(args);
        app.Run();
    }

    /// <summary>
    /// Wires up the gateway: token checks, scope policies, the per-client rate limit, a health check, and the
    /// YARP reverse proxy that forwards allowed requests to the Payment Instructions API.
    /// </summary>
    /// <remarks>
    /// The routes, the policy each route needs and the address they forward to live in the <c>ReverseProxy</c>
    /// section of appsettings.json, not in code.
    /// </remarks>
    private static WebApplication Build(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

        // Who may call: validate the Keycloak token and define the scope policies (see SecuritySetup).
        builder.Services.AddGatewaySecurity(builder.Configuration);
        // How often: a fixed window per OAuth client (see RateLimitingSetup).
        builder.Services.AddGatewayRateLimiting(builder.Configuration);
        // Errors come back as problem+json (RFC 7807), never as a stack trace.
        builder.Services.AddProblemDetails();
        builder.Services.AddHealthChecks();
        // YARP: routes and destinations are read from configuration.
        builder.Services.AddReverseProxy()
            .LoadFromConfig(builder.Configuration.GetSection(ReverseProxySectionName));

        WebApplication app = builder.Build();

        // Order matters. Unhandled errors are caught first. Then the token is read (401 if missing or invalid),
        // then the route's scope policy is checked (403 if the scope is missing), and only then is the request
        // counted by the rate limiter (429 if over the limit).
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();

        // Liveness only: Predicate = false runs no checks, so it answers 200 while the process is up.
        // Anonymous so Docker can call it without a token.
        app.MapHealthChecks(HealthLiveRoute, new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        // Everything else is forwarded to the API, if it got through the checks above.
        app.MapReverseProxy();

        return app;
    }
}
