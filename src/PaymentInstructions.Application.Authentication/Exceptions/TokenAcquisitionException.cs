namespace PaymentInstructions.Application.Authentication.Exceptions;

/// <summary>
/// No access token could be obtained: the identity provider refused us, sent an unusable reply, or couldn't be
/// reached.
/// </summary>
/// <remarks>
/// Thrown by <c>ClientCredentialsTokenProvider</c> before any request leaves the service. <c>PaymentServiceClient</c>
/// catches it and reports <c>TOKEN_UNAVAILABLE</c>: a safe retry for a submission (nothing was sent) and an
/// inconclusive check for a status lookup.
/// </remarks>
public sealed class TokenAcquisitionException : Exception
{
    /// <summary>Creates the exception with a message and, if there was one, the underlying network or JSON error.</summary>
    public TokenAcquisitionException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
