namespace PaymentInstructions.Infrastructure.Security;

public sealed class TokenAcquisitionException : Exception
{
    public TokenAcquisitionException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
