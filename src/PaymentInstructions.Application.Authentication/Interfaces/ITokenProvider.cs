namespace PaymentInstructions.Application.Authentication.Interfaces;

public interface ITokenProvider
{
    Task<string> GetTokenAsync(CancellationToken cancellationToken);
}
