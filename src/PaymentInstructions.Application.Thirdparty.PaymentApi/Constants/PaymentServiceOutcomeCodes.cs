using System.Net;

namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;

public static class PaymentServiceOutcomeCodes
{
    public const string Ok = "OK";
    public const string Timeout = "TIMEOUT";
    public const string ConnectionRefused = "CONNECTION_REFUSED";
    public const string ConnectionDropped = "CONNECTION_DROPPED";
    public const string CircuitOpen = "CIRCUIT_OPEN";
    public const string TokenUnavailable = "TOKEN_UNAVAILABLE";
    public const string UnreadableResponse = "UNREADABLE_RESPONSE";
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";
    public const string NotFound = "NOT_FOUND";

    public static string Http(HttpStatusCode status) => $"HTTP_{(int)status}";
}
