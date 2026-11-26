using System.Text.Json;
using PaymentInstructions.Application.Events.V1.Consumed;

namespace PaymentInstructions.Application.Helpers;

public static class ActivationJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web);

    /// <summary>Reads only the eventId, so the consumer can de-duplicate without validating the rest.</summary>
    public static Guid? TryReadEventId(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(payload);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("eventId", out JsonElement element)
                && element.ValueKind == JsonValueKind.String
                && element.TryGetGuid(out Guid eventId)
                && eventId != Guid.Empty)
            {
                return eventId;
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Returns null when the payload is not a JSON object of the expected shape.</summary>
    public static AnnuityActivatedV1? TryDeserialize(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<AnnuityActivatedV1>(payload, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
