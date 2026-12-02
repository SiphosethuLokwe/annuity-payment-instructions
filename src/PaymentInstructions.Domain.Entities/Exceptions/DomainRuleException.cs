namespace PaymentInstructions.Domain.Entities.Exceptions;

/// <summary>
/// Thrown when code asks an entity to do something its business rules don't allow (an amount of zero, a payment
/// day of 31, processing an inbox message that is already Processed). It means a bug or bad data got past the
/// checks before it, so nothing is saved.
/// </summary>
/// <remarks>Not sealed because <see cref="InvalidStatusTransitionException"/> is a more specific kind of it.</remarks>
public class DomainRuleException : Exception
{
    /// <summary>Creates the exception with a message that says which rule was broken.</summary>
    public DomainRuleException(string message)
        : base(message)
    {
    }
}
