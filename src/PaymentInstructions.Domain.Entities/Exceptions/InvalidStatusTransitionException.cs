using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities.Exceptions;

/// <summary>
/// Thrown when a payment instruction is asked to move to a status that isn't allowed from where it is now, for
/// example Succeeded back to Pending. Thrown by <c>PaymentInstruction.EnsureStatus</c>; nothing changes.
/// </summary>
/// <remarks>
/// <c>ResolveManualReviewHandler</c> catches it to answer "this instruction is not in ManualReview" (HTTP 409)
/// when an operator decides on an instruction that has already moved on.
/// </remarks>
public sealed class InvalidStatusTransitionException : DomainRuleException
{
    /// <summary>Creates the exception; the message names the reference and both statuses.</summary>
    public InvalidStatusTransitionException(string reference, PaymentInstructionStatus from, PaymentInstructionStatus to)
        : base($"Payment instruction {reference} cannot move from {from} to {to}.")
    {
        From = from;
        To = to;
    }

    /// <summary>The status the instruction was actually in.</summary>
    public PaymentInstructionStatus From { get; }

    /// <summary>The status the code tried to move it to.</summary>
    public PaymentInstructionStatus To { get; }
}
