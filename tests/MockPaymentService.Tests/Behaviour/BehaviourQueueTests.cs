using MockPaymentService.Behaviour;

namespace MockPaymentService.Tests.Behaviour;

public sealed class BehaviourQueueTests
{
    private readonly BehaviourQueue _queue = new();

    [Fact]
    public void NextSubmitMode_EmptyQueue_ReturnsSuccess()
    {
        Assert.Equal(BehaviourMode.Success, _queue.NextSubmitMode());
    }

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
