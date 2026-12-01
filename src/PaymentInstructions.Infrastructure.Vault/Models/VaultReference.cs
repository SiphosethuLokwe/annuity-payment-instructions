using System.Diagnostics.CodeAnalysis;

namespace PaymentInstructions.Infrastructure.Vault.Models;

/// <summary>A configuration value of the form VAULT:&lt;path&gt;:&lt;key&gt;. appsettings holds where a secret is, never the secret.</summary>
/// <remarks>Example: <c>VAULT:payment-instruction-service:kafka_password</c> is path <c>payment-instruction-service</c>, key <c>kafka_password</c>.</remarks>
public sealed record VaultReference(string Path, string Key)
{
    /// <summary>The marker that says "this value is a Vault reference, not the value itself".</summary>
    public const string Prefix = "VAULT:";

    /// <summary>
    /// Parses <c>VAULT:path:key</c>. Returns false for anything else, including a value with the prefix but the wrong
    /// number of parts, so an ordinary setting is never mistaken for a reference.
    /// </summary>
    public static bool TryParse(string? value, [NotNullWhen(true)] out VaultReference? reference)
    {
        reference = null;
        if (value is null || !value.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        string[] parts = value[Prefix.Length..].Split(':');
        if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
        {
            return false;
        }

        reference = new VaultReference(parts[0], parts[1]);
        return true;
    }

    /// <summary>Returns every configuration entry whose value is a Vault reference, with its configuration key.</summary>
    /// <remarks>Called by <c>VaultConfiguration.ResolveVaultReferencesAsync</c>.</remarks>
    public static IReadOnlyList<KeyValuePair<string, VaultReference>> FindReferences(IEnumerable<KeyValuePair<string, string?>> configuration) =>
        [.. configuration
            .Select(entry => TryParse(entry.Value, out VaultReference? reference) ? new KeyValuePair<string, VaultReference>(entry.Key, reference) : default)
            .Where(entry => entry.Value is not null)];
}
