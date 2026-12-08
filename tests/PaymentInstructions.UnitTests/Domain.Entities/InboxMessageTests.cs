using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Exceptions;

namespace PaymentInstructions.UnitTests.Domain.Entities;

/// <summary>
/// Unit tests for the <see cref="InboxMessage"/> entity: receiving, processing, rejecting, retrying and deferring a
/// message, and that only a Received message can change.
/// </summary>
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

    /// <summary>
    /// Even an empty payload is saved; it is judged later. Nothing from Kafka is thrown away before it is recorded.
    /// </summary>
    [Fact]
    public void Receive_EmptyPayload_StillReceivedSoNothingIsLost()
    {
        InboxMessage message = InboxMessage.Receive(null, "annuities.activated.v1", 0, 42, string.Empty, Now, null);

        Assert.Equal(InboxMessageStatus.Received, message.Status);
        Assert.Null(message.EventId);
    }

    [Fact]
    public void Receive_NegativeOffset_Throws()
    {
        Assert.Throws<DomainRuleException>(() => InboxMessage.Receive(EventId, "t", 0, -1, "{}", Now, null));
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

    /// <summary>
    /// Rejecting creates a separate rejected-message record; the inbox row itself has no "Rejected" status because it
    /// leaves the inbox.
    /// </summary>
    [Fact]
    public void Reject_Received_ReturnsTheRejectedMessageAndLeavesNoRejectionStateOnTheInboxRow()
    {
        InboxMessage message = Received();

        RejectedInboxMessage rejected = message.Reject(InboxRejectionReason.NotEligible, "Annuity is suspended.", "ANN-200001", Now);

        Assert.Equal(InboxRejectionReason.NotEligible, rejected.Reason);
        Assert.Equal("ANN-200001", rejected.AnnuityId);
        Assert.Equal(InboxMessageStatus.Received, message.Status);
    }

    [Fact]
    public void Reject_AlreadyProcessed_Throws()
    {
        InboxMessage message = Received();
        message.MarkProcessed(Guid.NewGuid(), Now);

        Assert.Throws<DomainRuleException>(() => message.Reject(InboxRejectionReason.InvalidPayload, "bad", null, Now));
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

    /// <summary>
    /// Waiting for something else to finish (a cancel at the Payment Service) is not a failed attempt: the attempt
    /// count is unchanged, so the wait can't mark the message Failed.
    /// </summary>
    [Fact]
    public void WaitUntil_Received_KeepsTheAttemptsAndSchedulesTheNextLook()
    {
        InboxMessage message = Received();
        DateTime next = Now.AddSeconds(10);

        message.WaitUntil("CANCEL_IN_PROGRESS", next);

        Assert.Equal(InboxMessageStatus.Received, message.Status);
        Assert.Equal(0, message.ProcessingAttempts);
        Assert.Equal(next, message.NextAttemptAtUtc);
        Assert.Equal("CANCEL_IN_PROGRESS", message.LastErrorCode);
    }

    [Fact]
    public void Defer_Received_MovesTheNextAttempt()
    {
        InboxMessage message = Received();
        DateTime until = Now.AddSeconds(30);

        message.Defer(until);

        Assert.Equal(until, message.NextAttemptAtUtc);
    }

    /// <summary>
    /// The enum numbers must match the rows in the status lookup table, or the foreign key would point at the wrong
    /// status.
    /// </summary>
    [Fact]
    public void Statuses_HaveTheValuesStoredInTheLookupTable()
    {
        Assert.Equal(1, (byte)InboxMessageStatus.Received);
        Assert.Equal(2, (byte)InboxMessageStatus.Processed);
        Assert.Equal(4, (byte)InboxMessageStatus.Failed);
    }

    /// <summary>
    /// Rejected messages live in their own table, so "Rejected" must not come back as an inbox status.
    /// </summary>
    [Fact]
    public void Statuses_RejectedIsNotAnInboxState()
    {
        Assert.DoesNotContain("Rejected", Enum.GetNames<InboxMessageStatus>());
    }

    /// <summary>
    /// A new Received message at offset 42.
    /// </summary>
    private static InboxMessage Received() =>
        InboxMessage.Receive(EventId, "annuities.activated.v1", 0, 42, "{}", Now, null);
}
