using System.Text.Json.Serialization;

namespace MockPaymentService.Payments;

/// <summary>The outcome as <c>POST /payments</c> and <c>POST /payments/{reference}/cancel</c> report it.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PaymentStatus>))]
public enum PaymentStatus
{
    Succeeded = 0,
    Rejected = 1,
    /// <summary>Succeeded earlier, then cancelled by <c>POST /payments/{reference}/cancel</c>.</summary>
    Cancelled = 2,
}
