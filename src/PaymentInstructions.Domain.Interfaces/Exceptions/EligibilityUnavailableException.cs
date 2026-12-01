namespace PaymentInstructions.Domain.Interfaces.Exceptions;

/// <summary>The annuity domain cannot be reached. The caller retries later; it never guesses eligibility.</summary>
/// <remarks>
/// Caught by <c>CreateInstructionFromInboxHandler</c>, which keeps the inbox message Received and schedules a retry
/// with <c>InboxMessage.RecordTransientFailure</c>.
/// </remarks>
public sealed class EligibilityUnavailableException : Exception
{
    /// <summary>Creates the exception, keeping the original error (timeout, connection refused) as the inner exception.</summary>
    public EligibilityUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
