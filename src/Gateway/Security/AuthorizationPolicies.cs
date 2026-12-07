namespace Gateway.Security;

// Referenced by name from the ReverseProxy:Routes section of appsettings.json.
internal static class AuthorizationPolicies
{
    /// <summary>Needs scope <c>payment-instructions.read</c>. Used by every route under <c>/api/v1</c> except the review and cancel routes.</summary>
    public const string StatusRead = "StatusRead";
    /// <summary>Needs scope <c>payment-instructions.review</c>. Used by <c>POST /api/v1/payment-instructions/{id}/review</c> and <c>.../cancel</c>.</summary>
    public const string ManualReview = "ManualReview";
}
