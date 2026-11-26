namespace PaymentInstructions.Application.Events.V1.Consumed;

/// <summary>
/// Consumed from annuities.activated.v1. Every property is nullable so a missing field
/// becomes a clear validation error rather than a deserialisation failure.
/// </summary>
public sealed record AnnuityActivatedV1
{
    public Guid? EventId { get; init; }

    public string? EventType { get; init; }

    public int? SchemaVersion { get; init; }

    public DateTime? OccurredAt { get; init; }

    public string? AnnuityId { get; init; }

    public string? ClientId { get; init; }

    public decimal? PaymentAmount { get; init; }

    public string? PaymentFrequency { get; init; }

    public int? PaymentDay { get; init; }

    public string? BankAccountId { get; init; }
}
