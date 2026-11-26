using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PaymentInstructions.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Archive schema (finished inbox and outbox rows are moved here by the nightly archive job) and
    /// read-only views that join the status names in, so the data is readable in SSMS.
    /// </summary>
    public partial class AddArchiveTablesAndViews : Migration
    {
        private const string CreateArchiveSchema = "IF SCHEMA_ID(N'archive') IS NULL EXEC(N'CREATE SCHEMA [archive]');";

        // Same columns as the working tables, no foreign keys (OUTPUT INTO requires that), plus when it was archived.
        private const string CreateArchiveInbox = @"
CREATE TABLE [archive].[InboxMessage] (
    [Id] bigint NOT NULL,
    [EventId] uniqueidentifier NULL,
    [Topic] varchar(200) NOT NULL,
    [Partition] int NOT NULL,
    [Offset] bigint NOT NULL,
    [Payload] nvarchar(max) NOT NULL,
    [StatusId] tinyint NOT NULL,
    [RejectionReasonCode] varchar(50) NULL,
    [RejectionDetail] nvarchar(500) NULL,
    [LastErrorCode] varchar(100) NULL,
    [ProcessingAttempts] int NOT NULL,
    [ReceivedAtUtc] datetime2(7) NOT NULL,
    [ProcessedAtUtc] datetime2(7) NULL,
    [PaymentInstructionId] uniqueidentifier NULL,
    [ArchivedAtUtc] datetime2(7) NOT NULL CONSTRAINT [DF_ArchiveInboxMessage_ArchivedAtUtc] DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT [PK_ArchiveInboxMessage] PRIMARY KEY ([Id])
);
CREATE INDEX [IX_ArchiveInboxMessage_EventId] ON [archive].[InboxMessage] ([EventId]);";

        private const string CreateArchiveOutbox = @"
CREATE TABLE [archive].[OutboxMessage] (
    [Id] bigint NOT NULL,
    [EventId] uniqueidentifier NOT NULL,
    [Topic] varchar(200) NOT NULL,
    [MessageKey] varchar(100) NOT NULL,
    [EventType] varchar(100) NOT NULL,
    [Payload] nvarchar(max) NOT NULL,
    [CreatedAtUtc] datetime2(7) NOT NULL,
    [PublishedAtUtc] datetime2(7) NULL,
    [PublishAttempts] int NOT NULL,
    [ArchivedAtUtc] datetime2(7) NOT NULL CONSTRAINT [DF_ArchiveOutboxMessage_ArchivedAtUtc] DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT [PK_ArchiveOutboxMessage] PRIMARY KEY ([Id])
);
CREATE INDEX [IX_ArchiveOutboxMessage_MessageKey] ON [archive].[OutboxMessage] ([MessageKey]);";

        private const string CreatePaymentInstructionView = @"
CREATE VIEW [dbo].[vw_PaymentInstruction] AS
SELECT
    pi.[Reference],
    s.[Name] AS [Status],
    pi.[AnnuityId],
    pi.[Amount],
    pi.[Currency],
    pi.[Frequency],
    pi.[PaymentDay],
    pi.[StatusVersion],
    pi.[SubmissionAttempts],
    pi.[ReconciliationAttempts],
    pi.[NextAttemptAtUtc],
    pi.[LeaseExpiresAtUtc],
    pi.[ExternalPaymentId],
    pi.[LastErrorCode],
    pi.[CreatedAtUtc],
    pi.[UpdatedAtUtc],
    pi.[Id]
FROM [dbo].[PaymentInstruction] pi
INNER JOIN [dbo].[PaymentInstructionStatus] s ON s.[Id] = pi.[StatusId];";

        private const string CreateInboxView = @"
CREATE VIEW [dbo].[vw_InboxMessage] AS
SELECT
    m.[Id],
    m.[EventId],
    s.[Name] AS [Status],
    m.[RejectionReasonCode],
    m.[RejectionDetail],
    m.[LastErrorCode],
    m.[ProcessingAttempts],
    m.[ReceivedAtUtc],
    m.[ProcessedAtUtc],
    m.[PaymentInstructionId],
    m.[Topic],
    m.[Partition],
    m.[Offset],
    m.[Payload]
FROM [dbo].[InboxMessage] m
INNER JOIN [dbo].[InboxMessageStatus] s ON s.[Id] = m.[StatusId];";

        private const string CreateAuditView = @"
CREATE VIEW [dbo].[vw_PaymentInstructionAudit] AS
SELECT
    pi.[Reference],
    a.[StatusVersion],
    f.[Name] AS [FromStatus],
    t.[Name] AS [ToStatus],
    a.[Reason],
    a.[Actor],
    a.[TraceId],
    a.[OccurredAtUtc],
    a.[PaymentInstructionId]
FROM [dbo].[PaymentInstructionAudit] a
INNER JOIN [dbo].[PaymentInstruction] pi ON pi.[Id] = a.[PaymentInstructionId]
INNER JOIN [dbo].[PaymentInstructionStatus] t ON t.[Id] = a.[ToStatusId]
LEFT JOIN [dbo].[PaymentInstructionStatus] f ON f.[Id] = a.[FromStatusId];";

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(CreateArchiveSchema);
            migrationBuilder.Sql(CreateArchiveInbox);
            migrationBuilder.Sql(CreateArchiveOutbox);
            migrationBuilder.Sql(CreatePaymentInstructionView);
            migrationBuilder.Sql(CreateInboxView);
            migrationBuilder.Sql(CreateAuditView);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS [dbo].[vw_PaymentInstructionAudit];");
            migrationBuilder.Sql("DROP VIEW IF EXISTS [dbo].[vw_InboxMessage];");
            migrationBuilder.Sql("DROP VIEW IF EXISTS [dbo].[vw_PaymentInstruction];");
            migrationBuilder.Sql("DROP TABLE IF EXISTS [archive].[OutboxMessage];");
            migrationBuilder.Sql("DROP TABLE IF EXISTS [archive].[InboxMessage];");
            migrationBuilder.Sql("IF SCHEMA_ID(N'archive') IS NOT NULL EXEC(N'DROP SCHEMA [archive]');");
        }
    }
}
