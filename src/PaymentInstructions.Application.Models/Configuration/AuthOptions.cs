using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>
/// How the API checks the access tokens of its callers (<c>Auth</c> section). This is for <b>incoming</b> calls;
/// our own outgoing token is <see cref="OAuthClientOptions"/>.
/// </summary>
/// <remarks>Read by <c>SecurityRegistration</c> (Presentation.Api) to set up JWT bearer validation.</remarks>
public sealed record AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>The token issuer, e.g. http://localhost:8180/realms/annuities.</summary>
    [Required]
    public required string Authority { get; init; }

    /// <summary>Where to fetch signing keys from inside the network, when it differs from the public issuer URL.</summary>
    public string? MetadataAddress { get; init; }

    /// <summary>The <c>aud</c> a caller's token must carry to be accepted by this API.</summary>
    public string Audience { get; init; } = "payment-instruction-api";

    /// <summary>False only for local Docker, where Keycloak runs on plain HTTP. Must be true in production.</summary>
    public bool RequireHttpsMetadata { get; init; }
}
