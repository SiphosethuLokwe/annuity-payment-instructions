using PaymentInstructions.Domain.Common;

namespace PaymentInstructions.Domain.PaymentInstructions;

public sealed class InvalidStatusTransitionException : DomainRuleException
{
    public InvalidStatusTransitionException(string reference, PaymentInstructionStatus from, PaymentInstructionStatus to)
        : base($"Payment instruction {reference} cannot move from {from} to {to}.")
    {
        From = from;
        To = to;
    }

    public PaymentInstructionStatus From { get; }

    public PaymentInstructionStatus To { get; }
}
