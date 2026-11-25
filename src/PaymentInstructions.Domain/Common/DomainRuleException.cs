namespace PaymentInstructions.Domain.Common;

public class DomainRuleException : Exception
{
    public DomainRuleException(string message)
        : base(message)
    {
    }
}
