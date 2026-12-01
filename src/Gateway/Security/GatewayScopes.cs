namespace Gateway.Security;

/// <summary>
/// The scopes a caller's token must carry to use our API. Keycloak only puts a scope in a token if it has been
/// assigned to that client, so this is how a read-only client is kept away from the review endpoint.
/// </summary>
internal static class GatewayScopes
{
    public const string StatusRead = "payment-instructions.read";
    public const string ManualReview = "payment-instructions.review";
}
