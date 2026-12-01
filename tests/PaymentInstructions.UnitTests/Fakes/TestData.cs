using System.Text.Json;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Events.V1.Consumed;
using PaymentInstructions.Application.Helpers;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.UnitTests.Fakes;

/// <summary>
/// Shared test data: the brief's example activation (ANN-100245, R18 500 monthly on the 25th), a fixed "now", and
/// default options.
/// </summary>
internal static class TestData
{
    /// <summary>
    /// A fixed "now" (30 Nov 2026 08:00 UTC), so time-based results are the same on every run.
    /// </summary>
    public static readonly DateTime Now = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);
    /// <summary>
    /// The event id of the valid activation.
    /// </summary>
    public static readonly Guid EventId = Guid.Parse("7c1e9a52-3b0f-4a7e-9d43-1f2b8c6d0e11");

    /// <summary>
    /// An activation that passes every rule; tests change one field with <c>with</c> to test one rule.
    /// </summary>
    public static AnnuityActivatedV1 ValidActivation() => new()
    {
        EventId = EventId,
        EventType = "AnnuityActivated",
        SchemaVersion = 1,
        OccurredAt = Now,
        AnnuityId = "ANN-100245",
        ClientId = "C-78456",
        PaymentAmount = 18500.00m,
        PaymentFrequency = "MONTHLY",
        PaymentDay = 25,
        BankAccountId = "BA-4598",
    };

    /// <summary>
    /// The activation as JSON, exactly as it would arrive from Kafka.
    /// </summary>
    public static string Json(AnnuityActivatedV1 activation) => JsonSerializer.Serialize(activation, ActivationJson.Options);

    /// <summary>
    /// The default backoff with no jitter, so retry times are predictable.
    /// </summary>
    public static RetryBackoff Backoff() =>
        new(Microsoft.Extensions.Options.Options.Create(new RetryBackoffOptions()), new FixedRandomSource());

    /// <summary>
    /// Processing options with the given attempt limits.
    /// </summary>
    public static IOptions<ProcessingOptions> Processing(int maxSubmissionAttempts = 5, int maxReconciliationAttempts = 10, int maxEligibilityAttempts = 5) =>
        Microsoft.Extensions.Options.Options.Create(new ProcessingOptions
        {
            MaxSubmissionAttempts = maxSubmissionAttempts,
            MaxReconciliationAttempts = maxReconciliationAttempts,
            MaxEligibilityAttempts = maxEligibilityAttempts,
        });

    /// <summary>
    /// A new Pending instruction built through the real <see cref="PaymentInstruction.Create"/>.
    /// </summary>
    public static PaymentInstruction Instruction(string reference = "P-12345", string annuityId = "ANN-100245") =>
        PaymentInstruction.Create(
            new NewPaymentInstruction
            {
                Id = Guid.NewGuid(),
                Reference = reference,
                SourceEventId = Guid.NewGuid(),
                AnnuityId = annuityId,
                ClientId = "C-78456",
                Amount = 18500.00m,
                Frequency = PaymentFrequency.Monthly,
                PaymentDay = 25,
                BankAccountId = "BA-4598",
                TraceParent = null,
            },
            Now,
            "test");
}
