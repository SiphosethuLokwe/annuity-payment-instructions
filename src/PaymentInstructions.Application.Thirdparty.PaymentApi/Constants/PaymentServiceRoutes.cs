namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;

/// <summary>The Payment Service paths, relative to the configured base address.</summary>
internal static class PaymentServiceRoutes
{
    /// <summary>POST here to submit a payment.</summary>
    public const string Payments = "payments";

    /// <summary>GET here to look up one payment by reference. The reference is URL-escaped.</summary>
    public static string Payment(string reference) => $"payments/{Uri.EscapeDataString(reference)}";

    /// <summary>POST here to cancel one payment by reference. The reference is URL-escaped.</summary>
    public static string Cancel(string reference) => $"payments/{Uri.EscapeDataString(reference)}/cancel";
}
