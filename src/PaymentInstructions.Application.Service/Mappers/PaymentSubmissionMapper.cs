using PaymentInstructions.Application.Constants;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.Application.Service.Mappers;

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
