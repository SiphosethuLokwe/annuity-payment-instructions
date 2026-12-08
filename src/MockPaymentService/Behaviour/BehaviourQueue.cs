using System.Collections.Concurrent;

namespace MockPaymentService.Behaviour;

/// <summary>
/// The script of upcoming failures. Each queued mode is used by one request and then removed; when nothing is
/// queued, requests succeed.
/// </summary>
/// <remarks>
/// Three queues: <see cref="BehaviourMode.StatusUnavailable"/> applies to status lookups (GET),
/// <see cref="BehaviourMode.CancelUnavailable"/> and <see cref="BehaviourMode.CancelRefused"/> to cancels, every
/// other mode to submissions (POST). Thread-safe, because requests are handled in parallel.
/// </remarks>
internal sealed class BehaviourQueue
{
    private readonly ConcurrentQueue<BehaviourMode> _submitModes = new();
    private readonly ConcurrentQueue<BehaviourMode> _statusModes = new();
    private readonly ConcurrentQueue<BehaviourMode> _cancelModes = new();

    /// <summary>Adds <paramref name="mode"/> <paramref name="count"/> times to the right queue.</summary>
    public void Enqueue(BehaviourMode mode, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ConcurrentQueue<BehaviourMode> target = mode switch
        {
            BehaviourMode.StatusUnavailable => _statusModes,
            BehaviourMode.CancelUnavailable or BehaviourMode.CancelRefused => _cancelModes,
            _ => _submitModes,
        };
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

    /// <summary>Takes the mode for the next cancel, or <see cref="BehaviourMode.Success"/> if nothing is queued.</summary>
    public BehaviourMode NextCancelMode() =>
        _cancelModes.TryDequeue(out BehaviourMode mode) ? mode : BehaviourMode.Success;

    /// <summary>Empties every queue.</summary>
    public void Clear()
    {
        _submitModes.Clear();
        _statusModes.Clear();
        _cancelModes.Clear();
    }
}
