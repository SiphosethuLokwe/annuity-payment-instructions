using System.Text.Json;
using PaymentInstructions.Application.Events.V1;
using PaymentInstructions.Application.Events.V1.Produced;
using PaymentInstructions.Application.Options;
using PaymentInstructions.Domain.Inbox;
using PaymentInstructions.Domain.PaymentInstructions;
using PaymentInstructions.Infrastructure.Persistence.Entities;

namespace PaymentInstructions.Infrastructure.Persistence;

internal static class OutboxMessageFactory
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static OutboxMessage StatusChanged(PaymentInstruction instruction, StatusTransition transition, KafkaTopicOptions topics)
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
        };
    }

    public static OutboxMessage Rejected(InboxRejection rejection, KafkaTopicOptions topics)
    {
        Guid eventId = Guid.CreateVersion7();
        PaymentInstructionRejectedV1 payload = new()
        {
            EventId = eventId,
            OccurredAt = rejection.OccurredAtUtc,
            SourceEventId = rejection.SourceEventId,
            AnnuityId = rejection.AnnuityId,
            ReasonCode = rejection.Reason.ToString(),
            Reason = rejection.Detail,
        };

        return new OutboxMessage
        {
            EventId = eventId,
            Topic = topics.Rejections,
            MessageKey = rejection.AnnuityId ?? rejection.SourceEventId?.ToString() ?? eventId.ToString(),
            EventType = EventTypes.PaymentInstructionRejected,
            Payload = JsonSerializer.Serialize(payload, JsonOptions),
            CreatedAtUtc = rejection.OccurredAtUtc,
        };
    }
}
