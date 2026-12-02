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
/// <remarks>
/// Example: docker-compose sets <c>OAuthClient__ClientSecret=VAULT:payment-instruction-service:client_secret</c>.
/// This reads path <c>payment-instruction-service</c>, key <c>client_secret</c>, and puts the real value in its place,
/// so the rest of the app just reads <c>OAuthClient:ClientSecret</c> as normal. Failing hard is deliberate: an app
/// that started with a missing secret would fail later, on the first payment, which is harder to diagnose.
/// </remarks>
public static class VaultConfiguration
{
    /// <summary>The environment variable the Vault token is read from when <c>Vault:Token</c> isn't set.</summary>
    public const string TokenEnvironmentVariable = "VAULT_TOKEN";

    /// <summary>
    /// Finds every <c>VAULT:path:key</c> value in the configuration, reads those secrets from Vault and adds them back
    /// on top, replacing the references. Does nothing if there are no references (for example in tests).
    /// </summary>
    /// <remarks>
    /// Called at the very start of <c>Program.cs</c> in Presentation.Api and in the Migrator, before services are
    /// registered, so everything after sees the real values. Each Vault path is read only once, even if several
    /// keys come from it.
    /// </remarks>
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

        // Added last, so these values win over the VAULT: references from appsettings and environment variables.
        configuration.AddInMemoryCollection(resolved);
    }

    /// <summary>
    /// Reads all keys at one KV v2 path. Any failure (Vault down, no permission, path missing) becomes an error that
    /// names the configuration key, so the startup log says exactly which setting couldn't be resolved.
    /// </summary>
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
