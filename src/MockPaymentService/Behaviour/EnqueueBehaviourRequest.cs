namespace MockPaymentService.Behaviour;

public sealed record EnqueueBehaviourRequest
{
    public const int MaxCount = 1000;

    public required BehaviourMode Mode { get; init; }

    public int Count { get; init; } = 1;
}
