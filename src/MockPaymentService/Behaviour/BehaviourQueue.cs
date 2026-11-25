using System.Collections.Concurrent;

namespace MockPaymentService.Behaviour;

internal sealed class BehaviourQueue
{
    private readonly ConcurrentQueue<BehaviourMode> _submitModes = new();
    private readonly ConcurrentQueue<BehaviourMode> _statusModes = new();

    public void Enqueue(BehaviourMode mode, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ConcurrentQueue<BehaviourMode> target = mode == BehaviourMode.StatusUnavailable ? _statusModes : _submitModes;
        for (int i = 0; i < count; i++)
        {
            target.Enqueue(mode);
        }
    }

    public BehaviourMode NextSubmitMode() =>
        _submitModes.TryDequeue(out BehaviourMode mode) ? mode : BehaviourMode.Success;

    public bool TryTakeStatusUnavailable() => _statusModes.TryDequeue(out _);

    public void Clear()
    {
        _submitModes.Clear();
        _statusModes.Clear();
    }
}
