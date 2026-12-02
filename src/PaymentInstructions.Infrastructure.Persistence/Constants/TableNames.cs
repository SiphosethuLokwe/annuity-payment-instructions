namespace PaymentInstructions.Infrastructure.Persistence.Constants;

/// <summary>Schema, table and sequence names used by the EF mappings, in one place.</summary>
internal static class TableNames
{
    public const string DefaultSchema = "dbo";
    /// <summary>Where the nightly archive job moves finished inbox, rejected and outbox rows.</summary>
    public const string ArchiveSchema = "archive";
    public const string PaymentInstruction = "PaymentInstruction";
    public const string PaymentInstructionAudit = "PaymentInstructionAudit";
    public const string PaymentInstructionStatus = "PaymentInstructionStatus";
    public const string PaymentInstructionStatusCheck = "PaymentInstructionStatusCheck";
    public const string InboxMessage = "InboxMessage";
    public const string InboxMessageStatus = "InboxMessageStatus";
    public const string RejectedInboxMessage = "RejectedInboxMessage";
    public const string OutboxMessage = "OutboxMessage";
    /// <summary>The SQL sequence the P-numbers (the Idempotency-Key) come from. See <c>ReferenceGenerator</c>.</summary>
    public const string PaymentReferenceSequence = "PaymentReferenceSequence";

    /// <summary>The first number the sequence hands out, so the first reference is P-12345 as in the brief.</summary>
    public const long FirstPaymentReference = 12345;
}
