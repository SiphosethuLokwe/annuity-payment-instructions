using System.Text.Json.Serialization;

namespace MockPaymentService.Payments;

[JsonConverter(typeof(JsonStringEnumConverter<PaymentStatus>))]
public enum PaymentStatus
{
    Succeeded = 0,
    Rejected = 1,
}
