using System.ComponentModel.DataAnnotations;

namespace Gateway.Configuration;

/// <summary>
/// Settings for the per-client rate limit, read from the <c>RateLimiting</c> section of appsettings.
/// Validated at startup.
/// </summary>
public sealed record RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>How many requests one client may make in one <see cref="Window"/>. Default 100.</summary>
    [Range(1, int.MaxValue)]
    public int PermitLimit { get; init; } = 100;

    /// <summary>Length of the fixed window. When it ends, every client's count starts again at zero. Default 1 minute.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan Window { get; init; } = TimeSpan.FromMinutes(1);
}
