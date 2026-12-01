using FluentValidation.TestHelper;
using MockPaymentService.Http;
using MockPaymentService.Payments;

namespace MockPaymentService.Tests.Payments;

/// <summary>
/// Tests for <see cref="SubmitPaymentRequestValidator"/>: the body checks a real provider would make before taking a
/// payment, so a bad request gets 400 and nothing is stored.
/// </summary>
public sealed class SubmitPaymentRequestValidatorTests
{
    private readonly SubmitPaymentRequestValidator _validator = new();

    private static SubmitPaymentRequest ValidRequest() => new()
    {
        Reference = "P-12345",
        AnnuityId = "ANN-100245",
        Amount = 12500.00m,
        Currency = "ZAR",
        Frequency = "Monthly",
        PaymentDay = 25,
        BankAccountId = "BA-778812",
    };

    [Fact]
    public void Validate_ValidRequest_HasNoErrors()
    {
        TestValidationResult<SubmitPaymentRequest> result = _validator.TestValidate(ValidRequest());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(nameof(SubmitPaymentRequest.Reference))]
    [InlineData(nameof(SubmitPaymentRequest.AnnuityId))]
    [InlineData(nameof(SubmitPaymentRequest.Frequency))]
    [InlineData(nameof(SubmitPaymentRequest.BankAccountId))]
    public void Validate_BlankRequiredText_HasErrorForThatField(string field)
    {
        SubmitPaymentRequest request = field switch
        {
            nameof(SubmitPaymentRequest.Reference) => ValidRequest() with { Reference = " " },
            nameof(SubmitPaymentRequest.AnnuityId) => ValidRequest() with { AnnuityId = "" },
            nameof(SubmitPaymentRequest.Frequency) => ValidRequest() with { Frequency = " " },
            _ => ValidRequest() with { BankAccountId = "" },
        };

        TestValidationResult<SubmitPaymentRequest> result = _validator.TestValidate(request);

        result.ShouldHaveValidationErrorFor(field);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_AmountNotPositive_HasAmountError(decimal amount)
    {
        TestValidationResult<SubmitPaymentRequest> result = _validator.TestValidate(ValidRequest() with { Amount = amount });

        result.ShouldHaveValidationErrorFor(x => x.Amount);
    }

    [Theory]
    [InlineData("ZA")]
    [InlineData("ZARR")]
    [InlineData("")]
    public void Validate_CurrencyNotThreeLetters_HasCurrencyError(string currency)
    {
        TestValidationResult<SubmitPaymentRequest> result = _validator.TestValidate(ValidRequest() with { Currency = currency });

        result.ShouldHaveValidationErrorFor(x => x.Currency);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32)]
    public void Validate_PaymentDayOutOfRange_HasPaymentDayError(int paymentDay)
    {
        TestValidationResult<SubmitPaymentRequest> result = _validator.TestValidate(ValidRequest() with { PaymentDay = paymentDay });

        result.ShouldHaveValidationErrorFor(x => x.PaymentDay);
    }

    /// <summary>
    /// Error keys must match the JSON the caller sent (camelCase), so the 400 says <c>amount</c>, not <c>Amount</c>.
    /// </summary>
    [Fact]
    public void ToErrorDictionary_UsesCamelCaseFieldNames()
    {
        IDictionary<string, string[]> errors = _validator.Validate(ValidRequest() with { Amount = 0 }).ToErrorDictionary();

        Assert.True(errors.ContainsKey("amount"));
    }
}
