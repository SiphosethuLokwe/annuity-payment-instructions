using System.Collections.Concurrent;

namespace MockPaymentService.Behaviour;

/// <summary>
/// The script of upcoming failures. Each queued mode is used by one request and then removed; when nothing is
/// queued, requests succeed.
/// </summary>
/// <remarks>
/// Two queues: <see cref="BehaviourMode.StatusUnavailable"/> applies to status lookups (GET), every other mode to
/// submissions (POST). Thread-safe, because requests are handled in parallel.
/// </remarks>
internal sealed class BehaviourQueue
{
    private readonly ConcurrentQueue<BehaviourMode> _submitModes = new();
    private readonly ConcurrentQueue<BehaviourMode> _statusModes = new();

    /// <summary>Adds <paramref name="mode"/> <paramref name="count"/> times to the right queue.</summary>
    public void Enqueue(BehaviourMode mode, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ConcurrentQueue<BehaviourMode> target = mode == BehaviourMode.StatusUnavailable ? _statusModes : _submitModes;
        for (int i = 0; i < count; i++)
        {
            target.Enqueue(mode);
        }
    }

    /// <summary>Takes the mode for the next POST, or <see cref="BehaviourMode.Success"/> if nothing is queued.</summary>
    public BehaviourMode NextSubmitMode() =>
        _submitModes.TryDequeue(out BehaviourMode mode) ? mode : BehaviourMode.Success;

    /// <summary>True (and uses up one entry) if the next status lookup should get 503.</summary>
    public bool TryTakeStatusUnavailable() => _statusModes.TryDequeue(out _);

    /// <summary>Empties both queues.</summary>
    public void Clear()
    {
        _submitModes.Clear();
        _statusModes.Clear();
    }
}
