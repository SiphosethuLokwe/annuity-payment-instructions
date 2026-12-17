namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;

internal static class PaymentClientConstants
{
    /// <summary>The named resilient client (and its pipeline's name in Polly's logs and metrics).</summary>
    public const string HttpClientName = "PaymentClient";

    public const string SubmitOperation = "submit";
    public const string StatusOperation = "status";
    public const string CancelOperation = "cancel";
}
