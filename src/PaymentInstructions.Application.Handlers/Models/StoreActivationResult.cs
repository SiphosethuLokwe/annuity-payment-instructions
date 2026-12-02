namespace PaymentInstructions.Application.Handlers.Models;

/// <summary>What happened to an incoming Kafka message. Both mean "safe to move on"; the difference is for logs and metrics.</summary>
public enum StoreActivationResult
{
    /// <summary>New message, saved to the inbox as Received.</summary>
    Saved = 1,
    /// <summary>Already received before (a Kafka redelivery or a duplicate publish); ignored.</summary>
    Duplicate = 2,
}
