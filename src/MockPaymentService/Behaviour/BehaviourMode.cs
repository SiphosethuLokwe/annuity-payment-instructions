using System.Text.Json;
using System.Text.Json.Serialization;

namespace MockPaymentService.Behaviour;

/// <summary>
/// How the mock should answer a request, so tests can make the "external" Payment Service fail in each way our
/// service has to handle. Queued with <c>POST /admin/behaviour</c>; each queued mode is used once.
/// </summary>
[JsonConverter(typeof(BehaviourModeJsonConverter))]
public enum BehaviourMode
{
    /// <summary>The payment is made: 200 with a payment id. Also what happens when nothing is queued.</summary>
    Success = 0,
    /// <summary>The payment is refused: 422 with <c>INVALID_BANK_ACCOUNT</c>. Stored, so a status check says Failed.</summary>
    Reject = 1,
    /// <summary>503 straight away. Nothing is carried out, so a later status check gets 404 and a resend is safe.</summary>
    Unavailable = 2,
    /// <summary>
    /// Nothing is carried out, and the 503 is held back for <c>TimeoutDelay</c>, so the caller times out first.
    /// The caller can't know it wasn't paid until the status check gets 404.
    /// </summary>
    Slow = 3,
    /// <summary>
    /// The payment <b>is</b> made, but the answer is held back for <c>TimeoutDelay</c>, so the caller times out.
    /// This is the P-12345 case: the status check then finds it Succeeded, and nothing must be resent.
    /// </summary>
    ProcessThenTimeout = 4,
    /// <summary>The next <c>GET /payments/{reference}</c> gets 503. Does not affect POSTs.</summary>
    StatusUnavailable = 5,
    /// <summary>The next <c>POST /payments/{reference}/cancel</c> gets 503 and nothing changes.</summary>
    CancelUnavailable = 6,
    /// <summary>
    /// Used up by the next cancel call: a succeeded payment is refused with 422 <c>CANCEL_NOT_ALLOWED</c> (too late,
    /// the payment run has started) and stays Succeeded. A cancel for any other payment answers as normal.
    /// </summary>
    CancelRefused = 7,
}

/// <summary>Reads and writes the modes in kebab-case (<c>"process-then-timeout"</c>); numbers are refused.</summary>
internal sealed class BehaviourModeJsonConverter()
    : JsonStringEnumConverter<BehaviourMode>(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false);
