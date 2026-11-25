using System.ComponentModel.DataAnnotations;

namespace MockPaymentService.Configuration;

public sealed record AuthOptions
{
    public const string SectionName = "Auth";
    public const string DefaultAudience = "payment-service";

    [Required]
    public required string Authority { get; init; }

    [Required]
    public string Audience { get; init; } = DefaultAudience;

    public bool RequireHttpsMetadata { get; init; }
}
