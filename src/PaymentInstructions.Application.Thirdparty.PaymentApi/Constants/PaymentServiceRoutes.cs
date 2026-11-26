namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;

internal static class PaymentServiceRoutes
{
    public const string Payments = "payments";

    public static string Payment(string reference) => $"payments/{Uri.EscapeDataString(reference)}";
}
