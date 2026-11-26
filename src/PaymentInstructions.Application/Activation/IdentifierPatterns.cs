using System.Text.RegularExpressions;

namespace PaymentInstructions.Application.Activation;

internal static partial class IdentifierPatterns
{
    [GeneratedRegex(@"^ANN-\d{1,20}$", RegexOptions.CultureInvariant)]
    public static partial Regex AnnuityId();

    [GeneratedRegex(@"^C-\d{1,20}$", RegexOptions.CultureInvariant)]
    public static partial Regex ClientId();

    [GeneratedRegex(@"^BA-\d{1,20}$", RegexOptions.CultureInvariant)]
    public static partial Regex BankAccountId();
}
