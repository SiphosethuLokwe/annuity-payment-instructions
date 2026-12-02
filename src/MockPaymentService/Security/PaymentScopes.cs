namespace MockPaymentService.Security;

/// <summary>
/// The scopes the Payment Service requires. Our service asks Keycloak for both when it gets its token.
/// </summary>
internal static class PaymentScopes
{
    /// <summary>Needed for <c>POST /payments</c>.</summary>
    public const string Submit = "payments.submit";
    /// <summary>Needed for <c>GET /payments/{reference}</c>.</summary>
    public const string Read = "payments.read";
}
