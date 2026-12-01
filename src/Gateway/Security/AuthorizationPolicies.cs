namespace Gateway.Security;

// Referenced by name from the ReverseProxy:Routes section of appsettings.json.
internal static class AuthorizationPolicies
{
    public const string StatusRead = "StatusRead";
    public const string ManualReview = "ManualReview";
}
