using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

public sealed record ActivationValidationOptions
{
    public const string SectionName = "ActivationValidation";

    [Range(1, 100_000_000)]
    public decimal MaxPaymentAmount { get; init; } = 1_000_000m;
}
