using FluentValidation;

namespace MockPaymentService.Payments;

/// <summary>Checks a <c>POST /payments</c> body the way a real provider would, so a bad request gets 400.</summary>
/// <remarks>
/// Shape and format only, like the main service's validators. Used by <c>PaymentEndpoints.SubmitAsync</c> before
/// anything is stored. The payment day allows 1 to 31 because a real provider would; our own service only sends 1 to 28.
/// </remarks>
internal sealed class SubmitPaymentRequestValidator : AbstractValidator<SubmitPaymentRequest>
{
    private const int CurrencyCodeLength = 3;
    private const int FirstPaymentDay = 1;
    private const int LastPaymentDay = 31;

    /// <summary>
    /// Sets up the rules. <c>CascadeMode.Stop</c> means each field reports only its first problem.
    /// </summary>
    public SubmitPaymentRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Reference).NotEmpty();
        RuleFor(x => x.AnnuityId).NotEmpty();
        RuleFor(x => x.Frequency).NotEmpty();
        RuleFor(x => x.BankAccountId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Currency)
            .NotEmpty()
            .Length(CurrencyCodeLength).WithMessage("Currency must be a three-letter ISO 4217 code.");
        RuleFor(x => x.PaymentDay).InclusiveBetween(FirstPaymentDay, LastPaymentDay);
    }
}
