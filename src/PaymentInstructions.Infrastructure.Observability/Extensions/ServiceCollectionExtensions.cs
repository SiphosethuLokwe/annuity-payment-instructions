using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Infrastructure.Observability.Metrics;
using Prometheus;

namespace PaymentInstructions.Infrastructure.Observability.Extensions;

/// <summary>Registers the Prometheus metrics with dependency injection.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IPaymentInstructionMetrics"/> backed by prometheus-net's default registry, which is what
    /// <c>/metrics</c> serves to Prometheus.
    /// </summary>
    /// <remarks>
    /// Called by <c>DependencyRegistration</c> (Presentation.Api). The rest of the code only sees the interface from
    /// Domain.Observability, so it never depends on Prometheus directly. A singleton: the metrics are created once in
    /// its constructor and shared by every job.
    /// </remarks>
    public static IServiceCollection AddPrometheusMetrics(this IServiceCollection services)
    {
        services.AddSingleton<IMetricFactory>(_ => Prometheus.Metrics.WithCustomRegistry(Prometheus.Metrics.DefaultRegistry));
        services.AddSingleton<IPaymentInstructionMetrics, PrometheusPaymentInstructionMetrics>();
        return services;
    }
}
