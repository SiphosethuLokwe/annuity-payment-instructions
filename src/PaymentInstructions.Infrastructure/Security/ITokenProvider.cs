namespace PaymentInstructions.Infrastructure.Security;

public interface ITokenProvider
{
    Task<string> GetTokenAsync(CancellationToken cancellationToken);
}
