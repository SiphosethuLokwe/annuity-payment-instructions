using System.Text.Json;

namespace MockPaymentService.Payments;

internal static class SubmitPaymentRequestValidator
{
    public const int MaxIdempotencyKeyLength = 128;

    private const int CurrencyCodeLength = 3;
    private const int FirstPaymentDay = 1;
    private const int LastPaymentDay = 31;

    public static IReadOnlyDictionary<string, string[]> Validate(SubmitPaymentRequest request)
    {
        Dictionary<string, string[]> errors = [];
        RequireText(errors, nameof(SubmitPaymentRequest.Reference), request.Reference);
        RequireText(errors, nameof(SubmitPaymentRequest.AnnuityId), request.AnnuityId);
        RequireText(errors, nameof(SubmitPaymentRequest.Frequency), request.Frequency);
        RequireText(errors, nameof(SubmitPaymentRequest.BankAccountId), request.BankAccountId);

        if (request.Amount <= 0)
        {
            errors[FieldName(nameof(SubmitPaymentRequest.Amount))] = ["Amount must be greater than zero."];
        }

        if (request.Currency?.Length != CurrencyCodeLength)
        {
            errors[FieldName(nameof(SubmitPaymentRequest.Currency))] = ["Currency must be a three-letter ISO 4217 code."];
        }

        if (request.PaymentDay is < FirstPaymentDay or > LastPaymentDay)
        {
            errors[FieldName(nameof(SubmitPaymentRequest.PaymentDay))] =
                [$"Payment day must be between {FirstPaymentDay} and {LastPaymentDay}."];
        }

        return errors;
    }

    private static void RequireText(Dictionary<string, string[]> errors, string propertyName, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors[FieldName(propertyName)] = [$"{propertyName} is required."];
        }
    }

    private static string FieldName(string propertyName) => JsonNamingPolicy.CamelCase.ConvertName(propertyName);
}
