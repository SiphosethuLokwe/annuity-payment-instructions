using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities.Exceptions;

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
