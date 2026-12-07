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

    /// <summary>
    /// Cancel behaviours wait for cancel calls, in the order queued, and are not used up by submissions or status checks.
    /// </summary>
    [Fact]
    public void NextCancelMode_CancelModesQueued_OnlyCancelCallsUseThemInOrder()
    {
        _queue.Enqueue(BehaviourMode.CancelUnavailable, 1);
        _queue.Enqueue(BehaviourMode.CancelRefused, 1);

        Assert.Equal(BehaviourMode.Success, _queue.NextSubmitMode());
        Assert.False(_queue.TryTakeStatusUnavailable());
        Assert.Equal(BehaviourMode.CancelUnavailable, _queue.NextCancelMode());
        Assert.Equal(BehaviourMode.CancelRefused, _queue.NextCancelMode());
        Assert.Equal(BehaviourMode.Success, _queue.NextCancelMode());
    }

    [Fact]
    public void Clear_QueuedModes_EmptiesAllQueues()
    {
        _queue.Enqueue(BehaviourMode.Slow, 2);
        _queue.Enqueue(BehaviourMode.StatusUnavailable, 2);
        _queue.Enqueue(BehaviourMode.CancelRefused, 2);

        _queue.Clear();

        Assert.Equal(BehaviourMode.Success, _queue.NextSubmitMode());
        Assert.False(_queue.TryTakeStatusUnavailable());
        Assert.Equal(BehaviourMode.Success, _queue.NextCancelMode());
    }
}
