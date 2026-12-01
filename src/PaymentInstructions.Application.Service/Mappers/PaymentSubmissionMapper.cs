using PaymentInstructions.Application.Constants;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.Application.Service.Mappers;

/// <summary>Turns an instruction into what is sent to the Payment Service.</summary>
internal static class PaymentSubmissionMapper
{
    /// <summary>
    /// Copies only the fields the Payment Service needs; the reference doubles as the Idempotency-Key.
    /// Used by <c>SubmitDueInstructionsHandler</c>.
    /// </summary>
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
