using Prometheus;
using Serilog;
using Serilog.Formatting.Compact;
using PaymentInstructions.Application;
using PaymentInstructions.Host.Api;
using PaymentInstructions.Host.Observability;
using PaymentInstructions.Host.Security;
using PaymentInstructions.Host.Workers;
using PaymentInstructions.Infrastructure;
using PaymentInstructions.Infrastructure.Secrets;

namespace PaymentInstructions.Host;

public sealed class Program
{
    private Program()
    {
    }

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

        builder.Services.AddApplication(builder.Configuration);
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddStatusApiSecurity(builder.Configuration);
        builder.Services.AddWorkers(builder.Configuration);
        builder.Services.AddTracing(builder.Configuration);
        builder.Services.AddProblemDetails();

        WebApplication app = builder.Build();

        app.UseSerilogRequestLogging();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapStatusEndpoints();
        app.MapHealthEndpoints();
        app.MapMetrics(ServiceInfo.MetricsPath);

        return app;
    }
}
