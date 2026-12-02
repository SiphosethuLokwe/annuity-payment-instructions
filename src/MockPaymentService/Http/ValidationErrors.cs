using System.Text.Json;
using FluentValidation.Results;

namespace MockPaymentService.Http;

/// <summary>Turns FluentValidation's result into the error dictionary a 400 <c>ValidationProblem</c> needs.</summary>
internal static class ValidationErrors
{
    /// <summary>
    /// Groups the errors by field, with the field names in camelCase so they match the JSON the caller sent
    /// (<c>amount</c>, not <c>Amount</c>).
    /// </summary>
    public static IDictionary<string, string[]> ToErrorDictionary(this ValidationResult result) =>
        result.Errors
            .GroupBy(error => JsonNamingPolicy.CamelCase.ConvertName(error.PropertyName))
            .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray());
}
