using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Domain.Entities;

/// <summary>
/// Unit tests for <see cref="RejectedInboxMessage"/>: a rejected message keeps the original message, its Kafka
/// position and why it was rejected, so it can be investigated and its redelivery recognised.
/// </summary>
public sealed class RejectedInboxMessageTests
{
    [Fact]
    public void Reject_ValidMessage_KeepsTheOriginalMessageAndWhyItWasRejected()
    {
        Guid eventId = Guid.NewGuid();
        InboxMessage message = InboxMessage.Receive(eventId, "annuities.activated.v1", 2, 41, "{\"annuityId\":\"ANN-200001\"}", TestData.Now, null);

        RejectedInboxMessage rejected = message.Reject(InboxRejectionReason.NotEligible, "Annuity is suspended.", "ANN-200001", TestData.Now.AddSeconds(5));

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

    /// <summary>
    /// A message too broken to have an event id is still kept, identified by topic, partition and offset.
    /// </summary>
    [Fact]
    public void Reject_MalformedMessageWithoutAnEventId_IsStillKeptByItsKafkaPosition()
    {
        InboxMessage message = InboxMessage.Receive(null, "annuities.activated.v1", 0, 7, "{broken", TestData.Now, null);

        RejectedInboxMessage rejected = message.Reject(InboxRejectionReason.MalformedPayload, "Not JSON.", null, TestData.Now);

        Assert.Null(rejected.EventId);
        Assert.Null(rejected.AnnuityId);
        Assert.Equal(7, rejected.Offset);
        Assert.Equal("{broken", rejected.Payload);
    }

    /// <summary>
    /// A very long rejection detail is cut to the column size instead of failing the save.
    /// </summary>
    [Fact]
    public void Reject_LongDetail_IsTruncatedToTheColumnLength()
    {
        InboxMessage message = InboxMessage.Receive(Guid.NewGuid(), "annuities.activated.v1", 0, 1, "{}", TestData.Now, null);

        RejectedInboxMessage rejected = message.Reject(InboxRejectionReason.InvalidPayload, new string('x', 2000), null, TestData.Now);

        Assert.Equal(RejectedInboxMessage.DetailMaxLength, rejected.Detail.Length);
    }
}
