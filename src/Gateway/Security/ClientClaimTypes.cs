namespace Gateway.Security;

/// <summary>Token claim names that identify which OAuth client is calling. Used for rate limiting and logs.</summary>
internal static class ClientClaimTypes
{
    /// <summary>"Authorized party": the claim Keycloak puts the client id in.</summary>
    public const string AuthorizedParty = "azp";
    /// <summary>Used by some other token issuers instead of <c>azp</c>; checked as a fallback.</summary>
    public const string ClientId = "client_id";
}
