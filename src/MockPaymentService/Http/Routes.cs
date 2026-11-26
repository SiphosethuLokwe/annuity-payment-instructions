namespace MockPaymentService.Http;

internal static class Routes
{
    public const string Payments = "/payments";
    public const string PaymentByReference = "/payments/{reference}";
    public const string AdminBehaviour = "/admin/behaviour";
    public const string AdminPayments = "/admin/payments";
    public const string HealthLive = "/health/live";
}
