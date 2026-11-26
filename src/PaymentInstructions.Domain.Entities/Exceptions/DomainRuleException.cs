namespace PaymentInstructions.Domain.Entities.Exceptions;

public class DomainRuleException : Exception
{
    public DomainRuleException(string message)
        : base(message)
    {
    }
}
