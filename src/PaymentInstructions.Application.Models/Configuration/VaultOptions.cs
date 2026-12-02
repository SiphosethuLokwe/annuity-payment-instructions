namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>
/// Where Vault is and how to log in (<c>Vault</c> section). Vault holds the secrets (client secret, SQL and Kafka
/// passwords) so they are never in appsettings or the image.
/// </summary>
/// <remarks>Read by <c>VaultConfiguration</c> at startup, before the rest of the configuration is used.</remarks>
public sealed record VaultOptions
{
    public const string SectionName = "Vault";

    /// <summary>
    /// Vault's URL. Needed only when some setting is a <c>VAULT:path:key</c> reference; if one is and this is
    /// missing, startup stops with an error.
    /// </summary>
    public Uri? Address { get; init; }

    /// <summary>Dev mode: a token from the VAULT_TOKEN environment variable. Production: Kubernetes auth instead.</summary>
    public string? Token { get; init; }

    /// <summary>The key/value secrets engine the secrets are stored under.</summary>
    public string MountPoint { get; init; } = "secret";
}
