using System.Net;

namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;

/// <summary>
/// The short codes saved in <c>LastErrorCode</c>, the audit reason and the metrics when a Payment Service call
/// doesn't simply succeed. They are what you see in SSMS and the logs when debugging.
/// </summary>
public static class PaymentServiceOutcomeCodes
{
    public const string Ok = "OK";

    /// <summary>We stopped waiting (5 s per attempt). On a POST this means Unknown.</summary>
    public const string Timeout = "TIMEOUT";

    /// <summary>No connection could be made, so the request never left. Safe to resend.</summary>
    public const string ConnectionRefused = "CONNECTION_REFUSED";

    /// <summary>The connection broke after it was made; the request may have arrived. On a POST this means Unknown.</summary>
    public const string ConnectionDropped = "CONNECTION_DROPPED";

    /// <summary>The circuit breaker is open, so the call was refused locally without being sent.</summary>
    public const string CircuitOpen = "CIRCUIT_OPEN";

    /// <summary>No access token from Keycloak, so the request was not sent.</summary>
    public const string TokenUnavailable = "TOKEN_UNAVAILABLE";

    /// <summary>A 2xx came back but the body was unreadable or incomplete (for example no payment id).</summary>
    public const string UnreadableResponse = "UNREADABLE_RESPONSE";

    /// <summary>The Payment Service already has this reference with a different body. Treated as Unknown.</summary>
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";

    /// <summary>The status lookup got a 404: the Payment Service never received the payment.</summary>
    public const string NotFound = "NOT_FOUND";

    /// <summary>A cancel refused because the payment is not live there (rejected): nothing to cancel.</summary>
    public const string PaymentNotActive = "PAYMENT_NOT_ACTIVE";

    /// <summary>The <c>LastErrorCode</c> column is varchar(100); a longer code from the Payment Service is cut to fit.</summary>
    public const int MaxCodeLength = 100;

    /// <summary>Builds a code from an HTTP status, for example <c>HTTP_503</c>.</summary>
    public static string Http(HttpStatusCode status) => $"HTTP_{(int)status}";
}
