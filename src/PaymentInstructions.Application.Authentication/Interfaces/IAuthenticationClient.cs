namespace PaymentInstructions.Application.Authentication.Interfaces;

/// <summary>Gets the bearer token for calls to other services (TFG <c>IAuthenticationClient</c>).</summary>
public interface IAuthenticationClient
{
    /// <summary>Returns a valid access token, cached where possible. Throws <c>TokenAcquisitionException</c> if none can be had.</summary>
    Task<string> GetBearerTokenAsync(CancellationToken cancellationToken);
}
