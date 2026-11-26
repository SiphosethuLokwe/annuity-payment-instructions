namespace PaymentInstructions.Application.Models.Configuration;

public sealed record KafkaTopicOptions
{
    public const string SectionName = "Kafka:Topics";

    public const string DefaultActivations = "annuities.activated.v1";
    public const string DefaultStatusChanges = "annuities.payment-instruction-status.v1";
    public const string DefaultRejections = "annuities.payment-instruction-rejections.v1";

    public string Activations { get; init; } = DefaultActivations;

    public string StatusChanges { get; init; } = DefaultStatusChanges;

    public string Rejections { get; init; } = DefaultRejections;
}
