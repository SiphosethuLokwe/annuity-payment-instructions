namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;

/// <summary>The <c>status</c> values the Payment Service sends that we act on. Anything else is treated as not final.</summary>
internal static class PaymentResponseStatuses
{
    public const string Succeeded = "Succeeded";
    public const string Failed = "Failed";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
}
