using System.Text.RegularExpressions;

namespace PaymentInstructions.Application.Constants;

/// <summary>
/// The format of the ids an activation must carry. Used by <c>AnnuityActivatedV1Validator</c>.
/// <c>[GeneratedRegex]</c> builds each regex at compile time: faster, and no regex is parsed at runtime.
/// </summary>
public static partial class IdentifierPatterns
{
    [GeneratedRegex(@"^ANN-\d{1,20}$", RegexOptions.CultureInvariant)]
    /// <summary>ANN- followed by 1 to 20 digits, for example ANN-1001.</summary>
    public static partial Regex AnnuityId();

    [GeneratedRegex(@"^C-\d{1,20}$", RegexOptions.CultureInvariant)]
    /// <summary>C- followed by 1 to 20 digits.</summary>
    public static partial Regex ClientId();

    [GeneratedRegex(@"^BA-\d{1,20}$", RegexOptions.CultureInvariant)]
    /// <summary>BA- followed by 1 to 20 digits. Only a reference to a bank account; no real account number is held.</summary>
    public static partial Regex BankAccountId();
}
