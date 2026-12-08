using PaymentInstructions.Infrastructure.Vault.Extensions;
using PaymentInstructions.Presentation.Api.Dependencies;
using PaymentInstructions.Presentation.Api.Endpoints;
using Prometheus;
using Serilog;
using Serilog.Formatting.Compact;

namespace PaymentInstructions.Presentation.Api;

/// <summary>
/// Entry point of the Payment Instruction Service: one process that hosts the status and review API, the Kafka
/// consumer and all the background jobs.
/// </summary>
public sealed class Program
{
    /// <summary>Never instantiated; private so nothing can. The class is public so the tests' <c>WebApplicationFactory&lt;Program&gt;</c> can find it.</summary>
    private Program()
    {
    }

    /// <summary>
    /// Starts the service. A bootstrap logger is set up first so even a startup failure (for example Vault
    /// unreachable) is logged as JSON before the process stops.
    /// </summary>
    public static async Task Main(string[] args)
    {
        Log.Logger = new LoggerConfiguration().WriteTo.Console(new RenderedCompactJsonFormatter()).CreateBootstrapLogger();

        try
        {
            WebApplication app = await BuildAsync(args);
            await app.RunAsync();
        }
        catch (Exception ex) when (ex is not HostAbortedException)
        {
            Log.Fatal(ex, "Payment Instruction Service stopped unexpectedly");
            throw;
        }
        finally
        {
            await Log.CloseAndFlushAsync();
        }
    }

    /// <summary>
    /// Builds the app: secrets from Vault, logging, services, security, tracing, then the middleware and endpoints.
    /// </summary>
    /// <remarks>
    /// Middleware order matters: request logging first (so every request is logged, including failures), then the
    /// exception handler (turns crashes into a 500 problem response), then authentication (who are you?) before
    /// authorization (are you allowed?). <c>/metrics</c> is mapped without a policy, for Prometheus to scrape.
    /// </remarks>
    public static async Task<WebApplication> BuildAsync(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

        // Replace VAULT:path:key values with the secrets before anything reads configuration.
        await builder.Configuration.ResolveVaultReferencesAsync();

        builder.Services.AddSerilog((services, logger) => logger
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Service", ServiceInfo.Name)
            .Enrich.WithProperty("Version", ServiceInfo.Version)
            .WriteTo.Console(new RenderedCompactJsonFormatter()));

        builder.Services.AddPaymentInstructionServices(builder.Configuration);
        builder.Services.AddStatusApiSecurity(builder.Configuration);
        builder.Services.AddTracing(builder.Configuration);
        builder.Services.AddProblemDetails();

        WebApplication app = builder.Build();

        app.UseSerilogRequestLogging();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapStatusEndpoints();
        app.MapManualReviewEndpoints();
        app.MapCancelInstructionEndpoints();
        app.MapHealthEndpoints();
        app.MapMetrics(ServiceInfo.MetricsPath);

        return app;
    }
}
