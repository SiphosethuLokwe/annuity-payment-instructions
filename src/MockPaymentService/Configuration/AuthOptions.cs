using System.ComponentModel.DataAnnotations;

namespace MockPaymentService.Configuration;

/// <summary>
/// Settings for checking incoming tokens, read from the <c>Auth</c> section of appsettings. Validated at startup.
/// </summary>
public sealed record AuthOptions
{
    public const string SectionName = "Auth";
    public const string DefaultAudience = "payment-service";

    /// <summary>
    /// The Keycloak realm URL. A token must have been issued by it, and its signing keys are downloaded from it.
    /// </summary>
    [Required]
    public required string Authority { get; init; }

    /// <summary>
    /// The token must be meant for <c>payment-service</c>, so a token issued for our own API can't be used here.
    /// </summary>
    [Required]
    public string Audience { get; init; } = DefaultAudience;

    /// <summary>
    /// False only for local docker-compose, where Keycloak runs on plain HTTP. Must be true in production.
    /// </summary>
    public bool RequireHttpsMetadata { get; init; }

    // Optional. Lets containers fetch discovery and signing keys over the internal network
    // while Authority stays the public issuer URL that appears in the tokens.
    public string? MetadataAddress { get; init; }
}
