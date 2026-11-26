using System.Diagnostics.CodeAnalysis;

namespace PaymentInstructions.Infrastructure.Vault.Models;

/// <summary>A configuration value of the form VAULT:&lt;path&gt;:&lt;key&gt;. appsettings holds where a secret is, never the secret.</summary>
public sealed record VaultReference(string Path, string Key)
{
    public const string Prefix = "VAULT:";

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

    public static IReadOnlyList<KeyValuePair<string, VaultReference>> FindReferences(IEnumerable<KeyValuePair<string, string?>> configuration) =>
        [.. configuration
            .Select(entry => TryParse(entry.Value, out VaultReference? reference) ? new KeyValuePair<string, VaultReference>(entry.Key, reference) : default)
            .Where(entry => entry.Value is not null)];
}
