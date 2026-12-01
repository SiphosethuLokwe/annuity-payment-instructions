using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.IntegrationTests.Support;

internal static class Builders
{
    public static readonly DateTime Now = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);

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

    public static InboxMessage Inbox(long offset, Guid? eventId = null, string payload = "{}") =>
        InboxMessage.Receive(eventId ?? Guid.NewGuid(), "annuities.activated.v1", 0, offset, payload, Now, null);
}
