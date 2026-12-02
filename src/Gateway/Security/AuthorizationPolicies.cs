namespace Gateway.Security;

// Referenced by name from the ReverseProxy:Routes section of appsettings.json.
internal static class AuthorizationPolicies
{
    /// <summary>Needs scope <c>payment-instructions.read</c>. Used by every route under <c>/api/v1</c> except the review route.</summary>
    public const string StatusRead = "StatusRead";
    /// <summary>Needs scope <c>payment-instructions.review</c>. Used by <c>POST /api/v1/payment-instructions/{id}/review</c>.</summary>
    public const string ManualReview = "ManualReview";
}
