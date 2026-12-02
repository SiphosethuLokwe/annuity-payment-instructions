using PaymentInstructions.Application.Events.V1.Consumed;
using PaymentInstructions.Application.Helpers;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Application.Helpers;

/// <summary>
/// Unit tests for <c>ActivationJson</c>: reading the event id and the full activation from the raw JSON payload,
/// safely.
/// </summary>
/// <remarks>
/// A payload that isn't valid JSON or has no usable event id returns null instead of throwing, so a bad message can
/// be rejected cleanly instead of crashing the job.
/// </remarks>
public sealed class ActivationJsonTests
{
    [Fact]
    public void TryReadEventId_ValidPayload_ReturnsTheEventId()
    {
        Assert.Equal(TestData.EventId, ActivationJson.TryReadEventId(TestData.Json(TestData.ValidActivation())));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"eventId\":\"nope\"}")]
    [InlineData("{\"eventId\":\"00000000-0000-0000-0000-000000000000\"}")]
    public void TryReadEventId_UnusablePayload_ReturnsNull(string payload)
    {
        Assert.Null(ActivationJson.TryReadEventId(payload));
    }

    [Fact]
    public void TryDeserialize_NotJson_ReturnsNull()
    {
        Assert.Null(ActivationJson.TryDeserialize("{not json"));
    }

    [Fact]
    public void TryDeserialize_BriefExample_ReadsEveryField()
    {
        AnnuityActivatedV1? activation = ActivationJson.TryDeserialize(TestData.Json(TestData.ValidActivation()));

        Assert.Equal(TestData.ValidActivation(), activation);
    }
}
