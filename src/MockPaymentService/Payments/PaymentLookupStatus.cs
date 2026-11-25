using System.Text.Json.Serialization;

namespace MockPaymentService.Payments;

[JsonConverter(typeof(JsonStringEnumConverter<PaymentLookupStatus>))]
public enum PaymentLookupStatus
{
    Succeeded = 0,
    Failed = 1,
}
