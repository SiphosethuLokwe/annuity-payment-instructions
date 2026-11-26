using FluentValidation;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Constants;
using PaymentInstructions.Application.Events.V1;
using PaymentInstructions.Application.Events.V1.Consumed;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Entities;

namespace PaymentInstructions.Application.Validators.V1;

/// <summary>Shape and format only. Eligibility and duplicates are checked by the handler. Messages never echo the value.</summary>
public sealed class AnnuityActivatedV1Validator : AbstractValidator<AnnuityActivatedV1>
{
    private const int AmountPrecision = 18;
    private const int AmountScale = 2;

    public AnnuityActivatedV1Validator(IOptions<ActivationValidationOptions> options)
    {
        decimal maxAmount = options.Value.MaxPaymentAmount;
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.EventId)
            .NotNull().WithMessage("eventId is required.")
            .NotEqual(Guid.Empty).WithMessage("eventId must not be empty.");

        RuleFor(x => x.EventType)
            .Equal(EventTypes.AnnuityActivated).WithMessage($"eventType must be {EventTypes.AnnuityActivated}.");

        RuleFor(x => x.OccurredAt)
            .NotNull().WithMessage("occurredAt is required.");

        RuleFor(x => x.AnnuityId)
            .NotEmpty().WithMessage("annuityId is required.")
            .Matches(IdentifierPatterns.AnnuityId()).WithMessage("annuityId must look like ANN-<digits>.");

        RuleFor(x => x.ClientId)
            .NotEmpty().WithMessage("clientId is required.")
            .Matches(IdentifierPatterns.ClientId()).WithMessage("clientId must look like C-<digits>.");

        RuleFor(x => x.BankAccountId)
            .NotEmpty().WithMessage("bankAccountId is required.")
            .Matches(IdentifierPatterns.BankAccountId()).WithMessage("bankAccountId must look like BA-<digits>.");

        RuleFor(x => x.PaymentAmount)
            .NotNull().WithMessage("paymentAmount is required.")
            .GreaterThan(0).WithMessage("paymentAmount must be greater than zero.")
            .LessThanOrEqualTo(maxAmount).WithMessage($"paymentAmount must not exceed {maxAmount}.")
            .PrecisionScale(AmountPrecision, AmountScale, ignoreTrailingZeros: true).WithMessage("paymentAmount must have at most 2 decimal places.");

        RuleFor(x => x.PaymentFrequency)
            .NotEmpty().WithMessage("paymentFrequency is required.")
            .Must(code => PaymentFrequencyCodes.TryParse(code, out _))
            .WithMessage($"paymentFrequency must be one of {string.Join(", ", PaymentFrequencyCodes.All)}.");

        RuleFor(x => x.PaymentDay)
            .NotNull().WithMessage("paymentDay is required.")
            .InclusiveBetween(PaymentInstruction.MinPaymentDay, PaymentInstruction.MaxPaymentDay)
            .WithMessage($"paymentDay must be between {PaymentInstruction.MinPaymentDay} and {PaymentInstruction.MaxPaymentDay}.");
    }
}
