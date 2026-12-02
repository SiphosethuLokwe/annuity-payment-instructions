using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.IntegrationTests.Support;

/// <summary>
/// Ready-made test data: a valid P-12345 instruction for ANN-100245 (R18 500 monthly on the 25th) and inbox messages,
/// so each test only spells out what it is actually about.
/// </summary>
internal static class Builders
{
    /// <summary>
    /// A fixed "now" (30 Nov 2026 08:00 UTC), so time-based results are the same on every run.
    /// </summary>
    public static readonly DateTime Now = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// A new Pending instruction built through the real <see cref="PaymentInstruction.Create"/>, so it passes the
    /// same rules as production data. Tests that need several use different references and annuity ids, because the
    /// database allows only one live instruction per annuity.
    /// </summary>
    public static PaymentInstruction Instruction(string reference = "P-12345", string annuityId = "ANN-100245", DateTime? now = null) =>
        PaymentInstruction.Create(
            new NewPaymentInstruction
            {
                Id = Guid.CreateVersion7(),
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
            now ?? Now,
            "test");

    /// <summary>
    /// A Received inbox message at the given Kafka offset, with a new event id unless one is given.
    /// </summary>
    public static InboxMessage Inbox(long offset, Guid? eventId = null, string payload = "{}") =>
        InboxMessage.Receive(eventId ?? Guid.NewGuid(), "annuities.activated.v1", 0, offset, payload, Now, null);
}
