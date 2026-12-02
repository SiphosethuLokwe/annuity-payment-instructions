using System.ComponentModel.DataAnnotations;

namespace MockPaymentService.Configuration;

/// <summary>Settings for the simulated failures, read from the <c>MockBehaviour</c> section. Validated at startup.</summary>
public sealed record MockBehaviourOptions
{
    public const string SectionName = "MockBehaviour";

    /// <summary>
    /// How long <see cref="Behaviour.BehaviourMode.Slow"/> and <see cref="Behaviour.BehaviourMode.ProcessThenTimeout"/>
    /// hold the response. Default 10 s: longer than our service's 5 s timeout, so our side always times out first.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:10:00")]
    public TimeSpan TimeoutDelay { get; init; } = TimeSpan.FromSeconds(10);
}
