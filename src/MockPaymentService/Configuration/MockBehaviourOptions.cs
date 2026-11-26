using System.ComponentModel.DataAnnotations;

namespace MockPaymentService.Configuration;

public sealed record MockBehaviourOptions
{
    public const string SectionName = "MockBehaviour";

    [Range(typeof(TimeSpan), "00:00:00", "00:10:00")]
    public TimeSpan TimeoutDelay { get; init; } = TimeSpan.FromSeconds(10);
}
