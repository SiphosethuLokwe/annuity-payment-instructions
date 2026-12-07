using System.Text.Json.Serialization;

namespace MockPaymentService.Payments;

/// <summary>The status as <c>GET /payments/{reference}</c> reports it. A rejected payment is reported as Failed.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PaymentLookupStatus>))]
public enum PaymentLookupStatus
{
    Succeeded = 0,
    Failed = 1,
    Cancelled = 2,
}
