using PaymentInstructions.Application.Abstractions;
using PaymentInstructions.Application.Activation;
using PaymentInstructions.Domain.PaymentInstructions;

namespace PaymentInstructions.Application.Instructions;

internal static class PaymentSubmissionMapper
{
    public static PaymentSubmission ToSubmission(this PaymentInstruction instruction) => new()
    {
        Reference = instruction.Reference,
        AnnuityId = instruction.AnnuityId,
        Amount = instruction.Amount,
        Currency = instruction.Currency,
        Frequency = PaymentFrequencyCodes.ToCode(instruction.Frequency),
        PaymentDay = instruction.PaymentDay,
        BankAccountId = instruction.BankAccountId,
    };
}
