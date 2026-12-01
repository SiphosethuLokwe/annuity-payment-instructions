using System.Text.Json;
using PaymentInstructions.Application.Events.V1.Consumed;

namespace PaymentInstructions.Application.Helpers;

/// <summary>Reads activation payloads (JSON) safely: bad JSON gives null, never an exception.</summary>
public static class ActivationJson
{
    /// <summary>Web defaults: camelCase names and case-insensitive reading, matching the event contract.</summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web);

    /// <summary>Reads only the eventId, so the consumer can de-duplicate without validating the rest.</summary>
    /// <remarks>
    /// Called by <c>AnnuityActivatedHandler</c> when a Kafka message arrives. Returns null for broken JSON, a missing
    /// or empty eventId: the message is still saved (keyed by topic/partition/offset) and rejected later.
    /// </remarks>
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
    /// <remarks>
    /// Called by <c>CreateInstructionFromInboxHandler</c>. A null result is rejected as <c>MalformedPayload</c>.
    /// </remarks>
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
