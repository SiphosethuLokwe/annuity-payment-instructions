using System.Text.Json;
using PaymentInstructions.Application.Events.V1;
using PaymentInstructions.Application.Events.V1.Produced;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Entities;

namespace PaymentInstructions.Infrastructure.Persistence.Factories;

internal static class OutboxMessageFactory
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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
