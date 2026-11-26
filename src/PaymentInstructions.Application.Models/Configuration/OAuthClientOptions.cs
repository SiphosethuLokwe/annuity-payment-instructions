using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>This service's own OAuth2 client, used to call the Payment Service. The secret comes from Vault.</summary>
public sealed record OAuthClientOptions
{
    public const string SectionName = "OAuthClient";

    [Required]
    public required Uri TokenEndpoint { get; init; }

    [Required]
    public required string ClientId { get; init; }

    [Required]
    public required string ClientSecret { get; init; }

    [Required]
    public required string Scope { get; init; }

    public TimeSpan RefreshBeforeExpiry { get; init; } = TimeSpan.FromSeconds(30);
}
