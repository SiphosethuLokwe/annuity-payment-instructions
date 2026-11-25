using PaymentInstructions.Domain.PaymentInstructions;

namespace PaymentInstructions.Application.Activation;

public static class PaymentFrequencyCodes
{
    public const string Monthly = "MONTHLY";
    public const string Quarterly = "QUARTERLY";
    public const string Annually = "ANNUALLY";

    public static IReadOnlyList<string> All { get; } = [Monthly, Quarterly, Annually];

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

    public static PaymentFrequency FromCode(string code) =>
        TryParse(code, out PaymentFrequency frequency)
            ? frequency
            : throw new ArgumentOutOfRangeException(nameof(code), code, "Unknown payment frequency code.");

    public static string ToCode(PaymentFrequency frequency) => frequency switch
    {
        PaymentFrequency.Monthly => Monthly,
        PaymentFrequency.Quarterly => Quarterly,
        PaymentFrequency.Annually => Annually,
        _ => throw new ArgumentOutOfRangeException(nameof(frequency), frequency, "Unknown payment frequency."),
    };
}
