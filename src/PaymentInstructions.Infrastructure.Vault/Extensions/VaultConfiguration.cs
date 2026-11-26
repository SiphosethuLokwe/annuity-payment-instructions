using Microsoft.Extensions.Configuration;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Infrastructure.Vault.Models;
using VaultSharp;
using VaultSharp.V1.AuthMethods.Token;
using VaultSharp.V1.Commons;

namespace PaymentInstructions.Infrastructure.Vault.Extensions;

/// <summary>
/// At start-up, replaces every VAULT:path:key configuration value with the secret read from Vault (KV v2).
/// A reference that cannot be resolved stops start-up with a message naming the key; there is no fallback.
/// </summary>
public static class VaultConfiguration
{
    public const string TokenEnvironmentVariable = "VAULT_TOKEN";

    public static async Task ResolveVaultReferencesAsync(this IConfigurationManager configuration, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        IReadOnlyList<KeyValuePair<string, VaultReference>> references = VaultReference.FindReferences(configuration.AsEnumerable());
        if (references.Count == 0)
        {
            return;
        }

        VaultOptions options = configuration.GetSection(VaultOptions.SectionName).Get<VaultOptions>() ?? new VaultOptions();
        string? token = options.Token ?? Environment.GetEnvironmentVariable(TokenEnvironmentVariable);
        if (options.Address is null || string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException(
                $"Configuration key '{references[0].Key}' refers to Vault, but Vault:Address or {TokenEnvironmentVariable} is not set.");
        }

        VaultClient client = new(new VaultClientSettings(options.Address.ToString(), new TokenAuthMethodInfo(token)));
        Dictionary<string, IDictionary<string, object>> secretsByPath = [];
        Dictionary<string, string?> resolved = [];

        foreach ((string configurationKey, VaultReference reference) in references)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!secretsByPath.TryGetValue(reference.Path, out IDictionary<string, object>? secrets))
            {
                secrets = await ReadAsync(client, reference.Path, options.MountPoint, configurationKey);
                secretsByPath[reference.Path] = secrets;
            }

            if (!secrets.TryGetValue(reference.Key, out object? value) || value is null)
            {
                throw new InvalidOperationException($"Configuration key '{configurationKey}': Vault path '{reference.Path}' has no key '{reference.Key}'.");
            }

            resolved[configurationKey] = value.ToString();
        }

        configuration.AddInMemoryCollection(resolved);
    }

    private static async Task<IDictionary<string, object>> ReadAsync(VaultClient client, string path, string mountPoint, string configurationKey)
    {
        try
        {
            Secret<SecretData> secret = await client.V1.Secrets.KeyValue.V2.ReadSecretAsync(path, mountPoint: mountPoint);
            return secret.Data.Data;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Configuration key '{configurationKey}': could not read Vault path '{path}'.", ex);
        }
    }
}
