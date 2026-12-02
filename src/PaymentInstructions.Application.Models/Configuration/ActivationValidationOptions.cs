using System.ComponentModel.DataAnnotations;

namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>
/// Settings for checking an incoming activation event (<c>ActivationValidation</c> section of appsettings).
/// </summary>
/// <remarks>Read by <c>AnnuityActivatedV1Validator</c>.</remarks>
public sealed record ActivationValidationOptions
{
    public const string SectionName = "ActivationValidation";

    /// <summary>
    /// The largest amount we accept in one activation. A sanity limit: a bigger amount is almost certainly a data
    /// error upstream, so the message is rejected rather than paid.
    /// </summary>
    [Range(1, 100_000_000)]
    public decimal MaxPaymentAmount { get; init; } = 1_000_000m;
}
