using System.Reflection;

namespace PaymentInstructions.Presentation.Api;

/// <summary>The service's name and version, used in logs, traces and metrics so you can tell which build produced them.</summary>
internal static class ServiceInfo
{
    public const string Name = "payment-instruction-service";
    public const string MetricsPath = "/metrics";

    /// <summary>The version stamped into the assembly at build time (InformationalVersion), or "dev" if the build set none.</summary>
    public static string Version { get; } =
        typeof(ServiceInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";
}
