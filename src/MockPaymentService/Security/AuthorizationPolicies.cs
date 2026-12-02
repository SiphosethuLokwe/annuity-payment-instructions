namespace MockPaymentService.Security;

/// <summary>Policy names for the payment endpoints; each requires one scope (see <see cref="PaymentScopes"/>).</summary>
internal static class AuthorizationPolicies
{
    public const string SubmitPayments = "SubmitPayments";
    public const string ReadPayments = "ReadPayments";
}
