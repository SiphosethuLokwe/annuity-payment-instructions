using PaymentInstructions.Application.Authentication.Interfaces;

namespace PaymentInstructions.IntegrationTests.Support;

internal sealed class StaticTokenProvider : ITokenProvider
{
    public Task<string> GetTokenAsync(CancellationToken cancellationToken) =>
        Task.FromResult(TestTokens.Create(TestTokens.PaymentServiceAudience, "payments.submit payments.read", "payment-instruction-service"));
}
