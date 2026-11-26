namespace PaymentInstructions.Application.Models.Configuration;

public sealed record VaultOptions
{
    public const string SectionName = "Vault";

    public Uri? Address { get; init; }

    /// <summary>Dev mode: a token from the VAULT_TOKEN environment variable. Production: Kubernetes auth instead.</summary>
    public string? Token { get; init; }

    public string MountPoint { get; init; } = "secret";
}
