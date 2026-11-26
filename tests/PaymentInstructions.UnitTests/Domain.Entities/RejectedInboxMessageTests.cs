using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Exceptions;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Domain.Entities;

public sealed class RejectedInboxMessageTests
{
    [Fact]
    public void From_RejectedMessage_KeepsTheOriginalMessageAndWhyItWasRejected()
    {
        Guid eventId = Guid.NewGuid();
        InboxMessage message = InboxMessage.Receive(eventId, "annuities.activated.v1", 2, 41, "{\"annuityId\":\"ANN-200001\"}", TestData.Now);
        message.Reject(InboxRejectionReason.NotEligible, "Annuity is suspended.", "ANN-200001", TestData.Now.AddSeconds(5));

        RejectedInboxMessage rejected = RejectedInboxMessage.From(message);

        Assert.Equal(message.Id, rejected.Id);
        Assert.Equal(eventId, rejected.EventId);
        Assert.Equal("annuities.activated.v1", rejected.Topic);
        Assert.Equal(2, rejected.Partition);
        Assert.Equal(41, rejected.Offset);
        Assert.Equal(message.Payload, rejected.Payload);
        Assert.Equal("ANN-200001", rejected.AnnuityId);
        Assert.Equal(InboxRejectionReason.NotEligible, rejected.Reason);
        Assert.Equal("Annuity is suspended.", rejected.Detail);
        Assert.Equal(TestData.Now, rejected.ReceivedAtUtc);
        Assert.Equal(TestData.Now.AddSeconds(5), rejected.RejectedAtUtc);
    }

    [Fact]
    public void From_MalformedMessageWithoutAnEventId_IsStillKeptByItsKafkaPosition()
    {
        InboxMessage message = InboxMessage.Receive(null, "annuities.activated.v1", 0, 7, "{broken", TestData.Now);
        message.Reject(InboxRejectionReason.MalformedPayload, "Not JSON.", null, TestData.Now);

        RejectedInboxMessage rejected = RejectedInboxMessage.From(message);

        Assert.Null(rejected.EventId);
        Assert.Null(rejected.AnnuityId);
        Assert.Equal(7, rejected.Offset);
        Assert.Equal("{broken", rejected.Payload);
    }

    [Fact]
    public void From_MessageThatWasNotRejected_Throws()
    {
        InboxMessage message = InboxMessage.Receive(Guid.NewGuid(), "annuities.activated.v1", 0, 1, "{}", TestData.Now);

        Assert.Throws<DomainRuleException>(() => RejectedInboxMessage.From(message));
    }
}
