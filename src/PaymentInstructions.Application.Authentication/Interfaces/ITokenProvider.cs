namespace PaymentInstructions.Application.Authentication.Interfaces;

/// <summary>Gives out an access token for calls to other services. The real one is <c>ClientCredentialsTokenProvider</c>.</summary>
public interface ITokenProvider
{
    /// <summary>Returns a valid access token, cached where possible. Throws <c>TokenAcquisitionException</c> if none can be had.</summary>
    Task<string> GetTokenAsync(CancellationToken cancellationToken);
}
