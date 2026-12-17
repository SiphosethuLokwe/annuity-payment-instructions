using PaymentInstructions.Application.Authentication.Interfaces;

namespace PaymentInstructions.IntegrationTests.Support;

/// <summary>
/// Replaces the Keycloak token client in end-to-end tests: always returns a test token with both Payment Service
/// scopes, which the in-process mock is set up to trust.
/// </summary>
internal sealed class StaticAuthenticationClient : IAuthenticationClient
{
    public Task<string> GetBearerTokenAsync(CancellationToken cancellationToken) =>
        Task.FromResult(TestTokens.Create(TestTokens.PaymentServiceAudience, "payments.submit payments.read", "payment-instruction-service"));
}
