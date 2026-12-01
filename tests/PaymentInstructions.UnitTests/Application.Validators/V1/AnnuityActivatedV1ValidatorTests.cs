using FluentValidation.Results;
using PaymentInstructions.Application.Events.V1.Consumed;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Validators.V1;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Application.Validators.V1;

/// <summary>
/// Unit tests for <c>AnnuityActivatedV1Validator</c>: the rules an activation event must pass before it can become a
/// payment instruction (required fields, id formats, amount range, frequency, payment day 1 to 28, event type).
/// Anything that fails is rejected with the field named.
/// </summary>
public sealed class AnnuityActivatedV1ValidatorTests
{
    /// <summary>
    /// The validator with a maximum payment amount of R1 000 000.
    /// </summary>
    private readonly AnnuityActivatedV1Validator _validator = new(Microsoft.Extensions.Options.Options.Create(new ActivationValidationOptions { MaxPaymentAmount = 1_000_000m }));

    [Fact]
    public void Validate_BriefExample_IsValid()
    {
        ValidationResult result = _validator.Validate(TestData.ValidActivation());

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Theory]
    [InlineData(nameof(AnnuityActivatedV1.AnnuityId))]
    [InlineData(nameof(AnnuityActivatedV1.ClientId))]
    [InlineData(nameof(AnnuityActivatedV1.BankAccountId))]
    [InlineData(nameof(AnnuityActivatedV1.PaymentFrequency))]
    public void Validate_MissingTextField_FailsOnThatField(string property)
    {
        AnnuityActivatedV1 activation = property switch
        {
            nameof(AnnuityActivatedV1.AnnuityId) => TestData.ValidActivation() with { AnnuityId = null },
            nameof(AnnuityActivatedV1.ClientId) => TestData.ValidActivation() with { ClientId = null },
            nameof(AnnuityActivatedV1.BankAccountId) => TestData.ValidActivation() with { BankAccountId = null },
            _ => TestData.ValidActivation() with { PaymentFrequency = null },
        };

        ValidationResult result = _validator.Validate(activation);

        Assert.Contains(result.Errors, e => e.PropertyName == property);
    }

    [Theory]
    [InlineData("ANN100245")]
    [InlineData("ANN-")]
    [InlineData("ann-100245")]
    [InlineData("ANN-12A")]
    public void Validate_BadAnnuityIdFormat_Fails(string annuityId)
    {
        ValidationResult result = _validator.Validate(TestData.ValidActivation() with { AnnuityId = annuityId });

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(AnnuityActivatedV1.AnnuityId));
    }

    [Theory]
    [InlineData("C78456", nameof(AnnuityActivatedV1.ClientId))]
    [InlineData("BA_4598", nameof(AnnuityActivatedV1.BankAccountId))]
    public void Validate_BadIdFormat_Fails(string value, string property)
    {
        AnnuityActivatedV1 activation = property == nameof(AnnuityActivatedV1.ClientId)
            ? TestData.ValidActivation() with { ClientId = value }
            : TestData.ValidActivation() with { BankAccountId = value };

        ValidationResult result = _validator.Validate(activation);

        Assert.Contains(result.Errors, e => e.PropertyName == property);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("100.001")]
    [InlineData("1000000.01")]
    public void Validate_BadAmount_Fails(string amount)
    {
        ValidationResult result = _validator.Validate(TestData.ValidActivation() with { PaymentAmount = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture) });

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(AnnuityActivatedV1.PaymentAmount));
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("1000000.00")]
    public void Validate_AmountAtTheBoundaries_IsValid(string amount)
    {
        ValidationResult result = _validator.Validate(TestData.ValidActivation() with { PaymentAmount = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture) });

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_MissingAmount_Fails()
    {
        ValidationResult result = _validator.Validate(TestData.ValidActivation() with { PaymentAmount = null });

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(AnnuityActivatedV1.PaymentAmount));
    }

    [Theory]
    [InlineData("WEEKLY")]
    [InlineData("monthly")]
    public void Validate_UnknownFrequency_Fails(string frequency)
    {
        ValidationResult result = _validator.Validate(TestData.ValidActivation() with { PaymentFrequency = frequency });

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(AnnuityActivatedV1.PaymentFrequency));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(29)]
    [InlineData(31)]
    public void Validate_PaymentDayOutOfRange_Fails(int day)
    {
        ValidationResult result = _validator.Validate(TestData.ValidActivation() with { PaymentDay = day });

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(AnnuityActivatedV1.PaymentDay));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(28)]
    public void Validate_PaymentDayAtTheBoundaries_IsValid(int day)
    {
        Assert.True(_validator.Validate(TestData.ValidActivation() with { PaymentDay = day }).IsValid);
    }

    [Fact]
    public void Validate_EmptyEventId_Fails()
    {
        ValidationResult result = _validator.Validate(TestData.ValidActivation() with { EventId = Guid.Empty });

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(AnnuityActivatedV1.EventId));
    }

    [Fact]
    public void Validate_WrongEventType_Fails()
    {
        ValidationResult result = _validator.Validate(TestData.ValidActivation() with { EventType = "AnnuityCancelled" });

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(AnnuityActivatedV1.EventType));
    }
}
