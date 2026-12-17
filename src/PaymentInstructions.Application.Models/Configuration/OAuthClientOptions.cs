using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>This service's own OAuth2 client, used to call the Payment Service. The secret comes from Vault.</summary>
/// <remarks>Read by <c>AuthenticationClient</c> (<c>OAuthClient</c> section).</remarks>
public sealed record OAuthClientOptions
{
    public const string SectionName = "OAuthClient";

    /// <summary>Keycloak's token URL for our realm, where the client credentials are exchanged for a token.</summary>
    [Required]
    public required Uri TokenEndpoint { get; init; }

    [Required]
    public required string ClientId { get; init; }

    /// <summary>
    /// Blank in appsettings. docker-compose sets it to <c>VAULT:payment-instruction-service:client_secret</c>, and
    /// <c>VaultConfiguration</c> swaps that for the real secret at startup.
    /// </summary>
    [Required]
    public required string ClientSecret { get; init; }

    /// <summary>The scopes asked for, space-separated: <c>payments.submit payments.read</c>. Least privilege.</summary>
    [Required]
    public required string Scope { get; init; }

    /// <summary>Fetch a new token this long before the current one expires, so it never expires mid-request.</summary>
    public TimeSpan RefreshBeforeExpiry { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>How long to wait for the token endpoint before giving up (the request is then not sent onwards).</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);
}
