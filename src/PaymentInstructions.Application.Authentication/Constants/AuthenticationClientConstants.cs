namespace PaymentInstructions.Application.Authentication.Constants;

internal static class AuthenticationClientConstants
{
    /// <summary>The named resilient client used only to call the token endpoint.</summary>
    public const string HttpClientName = "AuthenticationClient";

    public const string GrantTypeKey = "grant_type";
    public const string ClientIdKey = "client_id";
    public const string ClientSecretKey = "client_secret";
    public const string ScopeKey = "scope";
    public const string ClientCredentialsGrantType = "client_credentials";
}
