using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Exceptions;

namespace PaymentInstructions.UnitTests.Domain.Entities;

public sealed class InboxMessageTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid EventId = Guid.Parse("7c1e9a52-3b0f-4a7e-9d43-1f2b8c6d0e11");

    [Fact]
    public void Receive_NewMessage_IsReceivedAndDueNow()
    {
        InboxMessage message = Received();

        Assert.Equal(InboxMessageStatus.Received, message.Status);
        Assert.Equal(EventId, message.EventId);
        Assert.Equal(Now, message.NextAttemptAtUtc);
        Assert.Equal(Now, message.ReceivedAtUtc);
        Assert.Equal(0, message.ProcessingAttempts);
    }

    [Fact]
    public void Receive_EmptyPayload_StillReceivedSoNothingIsLost()
    {
        InboxMessage message = InboxMessage.Receive(null, "annuities.activated.v1", 0, 42, string.Empty, Now);

        Assert.Equal(InboxMessageStatus.Received, message.Status);
        Assert.Null(message.EventId);
    }

    [Fact]
    public void Receive_NegativeOffset_Throws()
    {
        Assert.Throws<DomainRuleException>(() => InboxMessage.Receive(EventId, "t", 0, -1, "{}", Now));
    }

    [Fact]
    public void MarkProcessed_Received_LinksTheInstruction()
    {
        InboxMessage message = Received();
        Guid instructionId = Guid.NewGuid();

        message.MarkProcessed(instructionId, Now);

        Assert.Equal(InboxMessageStatus.Processed, message.Status);
        Assert.Equal(instructionId, message.PaymentInstructionId);
        Assert.Equal(Now, message.ProcessedAtUtc);
    }

    [Fact]
    public void MarkProcessed_AlreadyProcessed_Throws()
    {
        InboxMessage message = Received();
        message.MarkProcessed(Guid.NewGuid(), Now);

        Assert.Throws<DomainRuleException>(() => message.MarkProcessed(Guid.NewGuid(), Now));
    }

    [Fact]
    public void Reject_Received_RecordsReasonAndARejectionToPublish()
    {
        InboxMessage message = Received();

        message.Reject(InboxRejectionReason.NotEligible, "Annuity is suspended.", "ANN-200001", Now);

        Assert.Equal(InboxMessageStatus.Rejected, message.Status);
        Assert.Equal(InboxRejectionReason.NotEligible, message.RejectionReason);
        InboxRejection rejection = Assert.IsType<InboxRejection>(message.RecordedRejection);
        Assert.Equal("ANN-200001", rejection.AnnuityId);
        Assert.Equal(InboxRejectionReason.NotEligible, rejection.Reason);
    }

    [Fact]
    public void Reject_LongDetail_IsTruncatedToTheColumnLength()
    {
        InboxMessage message = Received();

        message.Reject(InboxRejectionReason.InvalidPayload, new string('x', 2000), null, Now);

        Assert.Equal(InboxMessage.RejectionDetailMaxLength, message.RejectionDetail!.Length);
    }

    [Fact]
    public void RecordTransientFailure_AttemptsLeft_StaysReceivedAndSchedulesRetry()
    {
        InboxMessage message = Received();
        DateTime next = Now.AddSeconds(10);

        message.RecordTransientFailure("ELIGIBILITY_UNAVAILABLE", Now, next, maxAttempts: 3);

        Assert.Equal(InboxMessageStatus.Received, message.Status);
        Assert.Equal(1, message.ProcessingAttempts);
        Assert.Equal(next, message.NextAttemptAtUtc);
        Assert.Equal("ELIGIBILITY_UNAVAILABLE", message.LastErrorCode);
    }

    [Fact]
    public void RecordTransientFailure_AttemptsExhausted_IsFailed()
    {
        InboxMessage message = Received();

        message.RecordTransientFailure("ELIGIBILITY_UNAVAILABLE", Now, Now, maxAttempts: 2);
        message.RecordTransientFailure("ELIGIBILITY_UNAVAILABLE", Now, Now, maxAttempts: 2);

        Assert.Equal(InboxMessageStatus.Failed, message.Status);
    }

    [Fact]
    public void Defer_Received_MovesTheNextAttempt()
    {
        InboxMessage message = Received();
        DateTime until = Now.AddSeconds(30);

        message.Defer(until);

        Assert.Equal(until, message.NextAttemptAtUtc);
    }

    [Fact]
    public void Statuses_HaveTheValuesStoredInTheLookupTable()
    {
        Assert.Equal(1, (byte)InboxMessageStatus.Received);
        Assert.Equal(2, (byte)InboxMessageStatus.Processed);
        Assert.Equal(3, (byte)InboxMessageStatus.Rejected);
        Assert.Equal(4, (byte)InboxMessageStatus.Failed);
    }

    private static InboxMessage Received() =>
        InboxMessage.Receive(EventId, "annuities.activated.v1", 0, 42, "{}", Now);
}
