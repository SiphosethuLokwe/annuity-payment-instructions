namespace PaymentInstructions.Domain.Interfaces.Exceptions;

/// <summary>The annuity domain cannot be reached. The caller retries later; it never guesses eligibility.</summary>
public sealed class EligibilityUnavailableException : Exception
{
    public EligibilityUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
