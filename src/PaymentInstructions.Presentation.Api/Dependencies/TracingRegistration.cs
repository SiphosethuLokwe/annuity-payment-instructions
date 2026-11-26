using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using PaymentInstructions.Application.BackgroundJobs;

namespace PaymentInstructions.Presentation.Api.Dependencies;

internal static class TracingRegistration
{
    private const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>Spans for HTTP in and out, SQL, and one per worker iteration. Exported over OTLP when an endpoint is set.</summary>
    public static IServiceCollection AddTracing(this IServiceCollection services, IConfiguration configuration)
    {
        bool export = !string.IsNullOrWhiteSpace(configuration[OtlpEndpointKey]);

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(ServiceInfo.Name, serviceVersion: ServiceInfo.Version))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(WorkerTelemetry.ActivitySourceName)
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
