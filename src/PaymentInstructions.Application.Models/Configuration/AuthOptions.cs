using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

public sealed record AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>The token issuer, e.g. http://localhost:8180/realms/annuities.</summary>
    [Required]
    public required string Authority { get; init; }

    /// <summary>Where to fetch signing keys from inside the network, when it differs from the public issuer URL.</summary>
    public string? MetadataAddress { get; init; }

    public string Audience { get; init; } = "payment-instruction-api";

    public bool RequireHttpsMetadata { get; init; }
}
