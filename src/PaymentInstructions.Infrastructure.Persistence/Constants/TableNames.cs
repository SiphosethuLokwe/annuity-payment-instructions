namespace PaymentInstructions.Infrastructure.Persistence.Constants;

internal static class TableNames
{
    public const string DefaultSchema = "dbo";
    public const string ArchiveSchema = "archive";
    public const string PaymentInstruction = "PaymentInstruction";
    public const string PaymentInstructionAudit = "PaymentInstructionAudit";
    public const string PaymentInstructionStatus = "PaymentInstructionStatus";
    public const string PaymentInstructionStatusCheck = "PaymentInstructionStatusCheck";
    public const string InboxMessage = "InboxMessage";
    public const string InboxMessageStatus = "InboxMessageStatus";
    public const string RejectedInboxMessage = "RejectedInboxMessage";
    public const string OutboxMessage = "OutboxMessage";
    public const string PaymentReferenceSequence = "PaymentReferenceSequence";
    public const long FirstPaymentReference = 12345;
}
