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

    private Program()
    {
    }

    public static void Main(string[] args)
    {
        WebApplication app = Build(args);
        app.Run();
    }

    private static WebApplication Build(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

        builder.Services.AddGatewaySecurity(builder.Configuration);
        builder.Services.AddGatewayRateLimiting(builder.Configuration);
        builder.Services.AddProblemDetails();
        builder.Services.AddHealthChecks();
        builder.Services.AddReverseProxy()
            .LoadFromConfig(builder.Configuration.GetSection(ReverseProxySectionName));

        WebApplication app = builder.Build();

        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();

        app.MapHealthChecks(HealthLiveRoute, new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapReverseProxy();

        return app;
    }
}
