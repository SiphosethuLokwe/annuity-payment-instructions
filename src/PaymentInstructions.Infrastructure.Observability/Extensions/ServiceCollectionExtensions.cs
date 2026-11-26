using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Infrastructure.Observability.Metrics;
using Prometheus;

namespace PaymentInstructions.Infrastructure.Observability.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPrometheusMetrics(this IServiceCollection services)
    {
        services.AddSingleton<IMetricFactory>(_ => Prometheus.Metrics.WithCustomRegistry(Prometheus.Metrics.DefaultRegistry));
        services.AddSingleton<IPaymentInstructionMetrics, PrometheusPaymentInstructionMetrics>();
        return services;
    }
}
