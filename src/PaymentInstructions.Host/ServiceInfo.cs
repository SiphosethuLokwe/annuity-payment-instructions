using System.Reflection;

namespace PaymentInstructions.Host;

internal static class ServiceInfo
{
    public const string Name = "payment-instruction-service";
    public const string MetricsPath = "/metrics";

    public static string Version { get; } =
        typeof(ServiceInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";
}
