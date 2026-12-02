using System.Text.Json.Serialization;

namespace MockPaymentService.Payments;

/// <summary>The outcome as <c>POST /payments</c> reports it.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PaymentStatus>))]
public enum PaymentStatus
{
    Succeeded = 0,
    Rejected = 1,
}
