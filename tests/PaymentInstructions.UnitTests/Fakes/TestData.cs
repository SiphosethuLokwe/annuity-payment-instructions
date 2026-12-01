using System.Text.Json;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Events.V1.Consumed;
using PaymentInstructions.Application.Helpers;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.UnitTests.Fakes;

internal static class TestData
{
    public static readonly DateTime Now = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);
    public static readonly Guid EventId = Guid.Parse("7c1e9a52-3b0f-4a7e-9d43-1f2b8c6d0e11");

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

    public static string Json(AnnuityActivatedV1 activation) => JsonSerializer.Serialize(activation, ActivationJson.Options);

    public static RetryBackoff Backoff() =>
        new(Microsoft.Extensions.Options.Options.Create(new RetryBackoffOptions()), new FixedRandomSource());

    public static IOptions<ProcessingOptions> Processing(int maxSubmissionAttempts = 5, int maxReconciliationAttempts = 10, int maxEligibilityAttempts = 5) =>
        Microsoft.Extensions.Options.Options.Create(new ProcessingOptions
        {
            MaxSubmissionAttempts = maxSubmissionAttempts,
            MaxReconciliationAttempts = maxReconciliationAttempts,
            MaxEligibilityAttempts = maxEligibilityAttempts,
        });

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
