namespace MockPaymentService.Http;

/// <summary>The mock's URLs: the payment endpoints (submit, status, cancel), the test controls under /admin, and the health check.</summary>
internal static class Routes
{
    public const string Payments = "/payments";
    public const string PaymentByReference = "/payments/{reference}";
    public const string PaymentCancel = "/payments/{reference}/cancel";
    public const string AdminBehaviour = "/admin/behaviour";
    public const string AdminPayments = "/admin/payments";
    public const string HealthLive = "/health/live";
}
