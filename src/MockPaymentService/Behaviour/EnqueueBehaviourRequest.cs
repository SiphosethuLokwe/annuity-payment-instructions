namespace MockPaymentService.Behaviour;

/// <summary>Body of <c>POST /admin/behaviour</c>.</summary>
public sealed record EnqueueBehaviourRequest
{
    public const int MaxCount = 1000;

    public required BehaviourMode Mode { get; init; }

    /// <summary>How many requests in a row get this mode. 1 to <see cref="MaxCount"/>; default 1.</summary>
    public int Count { get; init; } = 1;
}
