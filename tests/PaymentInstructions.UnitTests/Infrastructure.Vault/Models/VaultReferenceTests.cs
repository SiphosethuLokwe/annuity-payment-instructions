using PaymentInstructions.Infrastructure.Vault.Models;

namespace PaymentInstructions.UnitTests.Infrastructure.Vault.Models;

/// <summary>
/// Unit tests for <c>VaultReference</c>: config values written as <c>VAULT:path:key</c> are recognised and replaced
/// with the secret from Vault at startup, so no secret sits in config files.
/// </summary>
public sealed class VaultReferenceTests
{
    [Fact]
    public void TryParse_ValidReference_ReturnsPathAndKey()
    {
        Assert.True(VaultReference.TryParse("VAULT:payment-instruction-service:sql_password", out VaultReference? reference));
        Assert.Equal("payment-instruction-service", reference!.Path);
        Assert.Equal("sql_password", reference.Key);
    }

    [Theory]
    [InlineData("plain value")]
    [InlineData("VAULT:")]
    [InlineData("VAULT:path")]
    [InlineData("VAULT::key")]
    [InlineData("VAULT:path:")]
    [InlineData("")]
    public void TryParse_NotAReference_ReturnsFalse(string value)
    {
        Assert.False(VaultReference.TryParse(value, out _));
    }

    [Fact]
    public void FindReferences_Configuration_ReturnsOnlyVaultValues()
    {
        Dictionary<string, string?> values = new()
        {
            ["Kafka:SaslPassword"] = "VAULT:payment-instruction-service:kafka_password",
            ["Kafka:BootstrapServers"] = "kafka:9092",
            ["Empty"] = null,
        };

        IReadOnlyList<KeyValuePair<string, VaultReference>> references = VaultReference.FindReferences(values);

        KeyValuePair<string, VaultReference> only = Assert.Single(references);
        Assert.Equal("Kafka:SaslPassword", only.Key);
        Assert.Equal("kafka_password", only.Value.Key);
    }
}
