using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Application.Constants;

/// <summary>
/// The text codes for payment frequency used on the wire and in the database (MONTHLY, QUARTERLY, ANNUALLY), and
/// the conversion to and from the <see cref="PaymentFrequency"/> enum. One place, so the codes can't drift apart.
/// </summary>
public static class PaymentFrequencyCodes
{
    public const string Monthly = "MONTHLY";
    public const string Quarterly = "QUARTERLY";
    public const string Annually = "ANNUALLY";

    /// <summary>Every valid code, for error messages.</summary>
    public static IReadOnlyList<string> All { get; } = [Monthly, Quarterly, Annually];

    /// <summary>
    /// Code to enum. False (not an exception) for an unknown or missing code. Used by the activation validator and
    /// when creating an instruction.
    /// </summary>
    public static bool TryParse(string? code, out PaymentFrequency frequency)
    {
        switch (code)
        {
            case Monthly:
                frequency = PaymentFrequency.Monthly;
                return true;
            case Quarterly:
                frequency = PaymentFrequency.Quarterly;
                return true;
            case Annually:
                frequency = PaymentFrequency.Annually;
                return true;
            default:
                frequency = default;
                return false;
        }
    }

    /// <summary>
    /// Code to enum, throwing on an unknown code. Used by EF Core when reading the <c>Frequency</c> column, where an
    /// unknown value would mean bad data in the database.
    /// </summary>
    public static PaymentFrequency FromCode(string code) =>
        TryParse(code, out PaymentFrequency frequency)
            ? frequency
            : throw new ArgumentOutOfRangeException(nameof(code), code, "Unknown payment frequency code.");

    /// <summary>
    /// Enum to code. Used when saving to the database, when sending to the Payment Service and in the status API.
    /// </summary>
    public static string ToCode(PaymentFrequency frequency) => frequency switch
    {
        PaymentFrequency.Monthly => Monthly,
        PaymentFrequency.Quarterly => Quarterly,
        PaymentFrequency.Annually => Annually,
        _ => throw new ArgumentOutOfRangeException(nameof(frequency), frequency, "Unknown payment frequency."),
    };
}
