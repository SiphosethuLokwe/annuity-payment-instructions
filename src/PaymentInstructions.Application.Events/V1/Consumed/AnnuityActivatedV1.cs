namespace PaymentInstructions.Application.Events.V1.Consumed;

/// <summary>
/// Consumed from annuities.activated.v1. Every property is nullable so a missing field
/// becomes a clear validation error rather than a deserialisation failure.
/// </summary>
public sealed record AnnuityActivatedV1
{
    /// <summary>Unique per event, set by the publisher. Used to spot duplicates and becomes the instruction's SourceEventId.</summary>
    public Guid? EventId { get; init; }

    public string? EventType { get; init; }

    /// <summary>Only version 1 is accepted; anything else is rejected as UnsupportedSchemaVersion.</summary>
    public int? SchemaVersion { get; init; }

    public DateTime? OccurredAt { get; init; }

    public string? AnnuityId { get; init; }

    public string? ClientId { get; init; }

    public decimal? PaymentAmount { get; init; }

    /// <summary>MONTHLY, QUARTERLY or ANNUALLY (see <c>PaymentFrequencyCodes</c>).</summary>
    public string? PaymentFrequency { get; init; }

    /// <summary>Day of the month to pay, 1 to 28 (so it exists in every month).</summary>
    public int? PaymentDay { get; init; }

    public string? BankAccountId { get; init; }
}
