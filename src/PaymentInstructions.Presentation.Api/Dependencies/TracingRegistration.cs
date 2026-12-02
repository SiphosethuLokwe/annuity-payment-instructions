using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using PaymentInstructions.Application.BackgroundJobs;
using PaymentInstructions.Application.Service.Tracing;

namespace PaymentInstructions.Presentation.Api.Dependencies;

/// <summary>OpenTelemetry tracing setup.</summary>
internal static class TracingRegistration
{
    /// <summary>The standard OpenTelemetry setting. If it isn't set, spans are still created (for logs) but not exported.</summary>
    private const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>Spans for HTTP in and out, SQL, one per worker iteration and one per instruction step. Exported over OTLP when an endpoint is set.</summary>
    /// <remarks>
    /// Called by <c>Program.BuildAsync</c>. The two <c>AddSource</c> lines listen to our own spans (worker runs and
    /// instruction steps); the three instrumentations add spans for incoming HTTP, outgoing HTTP and SQL.
    /// </remarks>
    public static IServiceCollection AddTracing(this IServiceCollection services, IConfiguration configuration)
    {
        bool export = !string.IsNullOrWhiteSpace(configuration[OtlpEndpointKey]);

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(ServiceInfo.Name, serviceVersion: ServiceInfo.Version))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(WorkerTelemetry.ActivitySourceName)
                    .AddSource(InstructionTracing.ActivitySourceName)
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddSqlClientInstrumentation();

                if (export)
                {
                    tracing.AddOtlpExporter();
                }
            });

        return services;
    }
}
