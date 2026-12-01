namespace PaymentInstructions.Application.Models.Configuration;

/// <summary>
/// The Kafka topic names (<c>Kafka:Topics</c> section). The <c>.v1</c> suffix is the message version: a breaking
/// change to a message would go to a new <c>.v2</c> topic.
/// </summary>
/// <remarks>
/// Read by <c>ActivationConsumerWorker</c> (what to subscribe to) and by the outbox code in
/// <c>PaymentInstructionsDbContext</c> / <c>OutboxMessageFactory</c> (which topic each event goes to).
/// </remarks>
public sealed record KafkaTopicOptions
{
    public const string SectionName = "Kafka:Topics";

    public const string DefaultActivations = "annuities.activated.v1";
    public const string DefaultStatusChanges = "annuities.payment-instruction-status.v1";
    public const string DefaultRejections = "annuities.payment-instruction-rejections.v1";

    /// <summary>Incoming: the annuity system publishes an event here when an annuity is activated.</summary>
    public string Activations { get; init; } = DefaultActivations;

    /// <summary>Outgoing: one event per status change of a payment instruction, sent through the outbox.</summary>
    public string StatusChanges { get; init; } = DefaultStatusChanges;

    /// <summary>Outgoing: one event per activation we rejected (invalid, not eligible, annuity already has a live instruction and so on).</summary>
    public string Rejections { get; init; } = DefaultRejections;
}
