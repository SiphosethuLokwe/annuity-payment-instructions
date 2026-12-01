using System.Text.Json;
using PaymentInstructions.Application.Events.V1;
using PaymentInstructions.Application.Events.V1.Produced;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Entities;

namespace PaymentInstructions.Infrastructure.Persistence.Factories;

/// <summary>
/// Builds the outbox rows (the events waiting to be published to Kafka). Called only by
/// <c>PaymentInstructionsDbContext</c> while it saves, so each event is in the same transaction as the change it reports.
/// </summary>
internal static class OutboxMessageFactory
{
    /// <summary>camelCase JSON, the same shape the consumers expect.</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// A <c>PaymentInstructionStatusChangedV1</c> event for one status change, on the status-changes topic.
    /// </summary>
    /// <remarks>
    /// The Kafka key is the instruction id, so every event for one instruction goes to the same partition and
    /// consumers see them in order. <c>StatusVersion</c> lets a consumer ignore an older event that arrives late;
    /// <c>EventId</c> lets it ignore a duplicate (delivery is at-least-once).
    /// </remarks>
    public static OutboxMessage StatusChanged(PaymentInstruction instruction, StatusTransition transition, KafkaTopicOptions topics, string? traceParent)
    {
        Guid eventId = Guid.CreateVersion7();
        PaymentInstructionStatusChangedV1 payload = new()
        {
            EventId = eventId,
            OccurredAt = transition.OccurredAtUtc,
            InstructionId = instruction.Id,
            Reference = instruction.Reference,
            AnnuityId = instruction.AnnuityId,
            Status = transition.To.ToString(),
            PreviousStatus = transition.From?.ToString(),
            StatusVersion = transition.StatusVersion,
        };

        return new OutboxMessage
        {
            EventId = eventId,
            Topic = topics.StatusChanges,
            MessageKey = instruction.Id.ToString(),
            EventType = EventTypes.PaymentInstructionStatusChanged,
            Payload = JsonSerializer.Serialize(payload, JsonOptions),
            CreatedAtUtc = transition.OccurredAtUtc,
            TraceParent = traceParent,
        };
    }

    /// <summary>
    /// A <c>PaymentInstructionRejectedV1</c> event for an activation that was refused (bad payload, not eligible,
    /// annuity already has a live instruction), on the rejections topic.
    /// </summary>
    /// <remarks>
    /// The key is the annuity id when the message had a usable one; otherwise the source event id, and as a last
    /// resort the new event id, because a malformed message may have neither.
    /// </remarks>
    public static OutboxMessage Rejected(RejectedInboxMessage rejection, KafkaTopicOptions topics, string? traceParent)
    {
        Guid eventId = Guid.CreateVersion7();
        PaymentInstructionRejectedV1 payload = new()
        {
            EventId = eventId,
            OccurredAt = rejection.RejectedAtUtc,
            SourceEventId = rejection.EventId,
            AnnuityId = rejection.AnnuityId,
            ReasonCode = rejection.Reason.ToString(),
            Reason = rejection.Detail,
        };

        return new OutboxMessage
        {
            EventId = eventId,
            Topic = topics.Rejections,
            MessageKey = rejection.AnnuityId ?? rejection.EventId?.ToString() ?? eventId.ToString(),
            EventType = EventTypes.PaymentInstructionRejected,
            Payload = JsonSerializer.Serialize(payload, JsonOptions),
            CreatedAtUtc = rejection.RejectedAtUtc,
            TraceParent = traceParent,
        };
    }
}
