namespace PaymentInstructions.Infrastructure.PaymentService;

internal static class PaymentServiceRoutes
{
    public const string Payments = "payments";

    public static string Payment(string reference) => $"payments/{Uri.EscapeDataString(reference)}";
}
