using System.ComponentModel.DataAnnotations;

namespace Gateway.Configuration;

/// <summary>
/// Settings for checking incoming tokens, read from the <c>Auth</c> section of appsettings.
/// </summary>
/// <remarks>
/// Validated at startup (<c>ValidateOnStart</c>), so a missing Authority stops the gateway from starting
/// instead of failing on the first request.
/// </remarks>
public sealed record AuthOptions
{
    public const string SectionName = "Auth";
    public const string DefaultAudience = "payment-instruction-api";

    /// <summary>
    /// The Keycloak realm URL. A token must have been issued by it (the <c>iss</c> claim), and the gateway
    /// downloads Keycloak's signing keys from it to check the token's signature.
    /// </summary>
    [Required]
    public required string Authority { get; init; }

    /// <summary>
    /// Who the token must be meant for (the <c>aud</c> claim). A token Keycloak issued for a different API,
    /// for example <c>payment-service</c>, is refused here.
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
