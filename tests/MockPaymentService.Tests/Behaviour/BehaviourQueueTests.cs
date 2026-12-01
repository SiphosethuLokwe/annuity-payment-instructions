using MockPaymentService.Behaviour;

namespace MockPaymentService.Tests.Behaviour;

/// <summary>
/// Unit tests for the mock's <c>BehaviourQueue</c>.
/// </summary>
/// <remarks>
/// There are two queues: one for submissions and one for status checks (<c>status-unavailable</c>). These prove each
/// behaviour only affects the endpoint it is meant for, and that an empty queue means success.
/// </remarks>
public sealed class BehaviourQueueTests
{
    private readonly BehaviourQueue _queue = new();

    [Fact]
    public void NextSubmitMode_EmptyQueue_ReturnsSuccess()
    {
        Assert.Equal(BehaviourMode.Success, _queue.NextSubmitMode());
    }

    /// <summary>
    /// A status-check failure queued for the GET must not be used up by a POST; it waits for the next status check
    /// and is used exactly once.
    /// </summary>
    [Fact]
    public void NextSubmitMode_StatusUnavailableQueued_IgnoresIt()
    {
        _queue.Enqueue(BehaviourMode.StatusUnavailable, 1);

        Assert.Equal(BehaviourMode.Success, _queue.NextSubmitMode());
        Assert.True(_queue.TryTakeStatusUnavailable());
        Assert.False(_queue.TryTakeStatusUnavailable());
    }

    [Fact]
    public void Clear_QueuedModes_EmptiesBothQueues()
    {
        _queue.Enqueue(BehaviourMode.Slow, 2);
        _queue.Enqueue(BehaviourMode.StatusUnavailable, 2);

        _queue.Clear();

        Assert.Equal(BehaviourMode.Success, _queue.NextSubmitMode());
        Assert.False(_queue.TryTakeStatusUnavailable());
    }
}
