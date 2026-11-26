using System.Text.Json;
using System.Text.Json.Serialization;

namespace MockPaymentService.Behaviour;

[JsonConverter(typeof(BehaviourModeJsonConverter))]
public enum BehaviourMode
{
    Success = 0,
    Reject = 1,
    Unavailable = 2,
    Slow = 3,
    ProcessThenTimeout = 4,
    StatusUnavailable = 5,
}

internal sealed class BehaviourModeJsonConverter()
    : JsonStringEnumConverter<BehaviourMode>(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false);
