using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PaymentInstructions.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Rejected activations leave the inbox as soon as they are rejected and are kept in RejectedInboxMessage
    /// (with the original payload and the reason), so InboxMessage only holds work in progress. Adds the archive
    /// table the nightly job moves them to, a view for SSMS, and moves rejected rows already in the inbox.
    /// </summary>
    public partial class MoveRejectedMessagesOutOfInbox : Migration
    {
        // Same columns as the working table, no indexes besides the key (OUTPUT INTO target), plus when it was archived.
        private const string CreateArchiveRejected = @"
CREATE TABLE [archive].[RejectedInboxMessage] (
    [Id] bigint NOT NULL,
    [EventId] uniqueidentifier NULL,
    [Topic] varchar(200) NOT NULL,
    [Partition] int NOT NULL,
    [Offset] bigint NOT NULL,
    [Payload] nvarchar(max) NOT NULL,
    [AnnuityId] varchar(50) NULL,
    [RejectionReasonCode] varchar(50) NOT NULL,
    [RejectionDetail] nvarchar(500) NOT NULL,
    [ProcessingAttempts] int NOT NULL,
    [ReceivedAtUtc] datetime2(7) NOT NULL,
    [RejectedAtUtc] datetime2(7) NOT NULL,
    [ArchivedAtUtc] datetime2(7) NOT NULL CONSTRAINT [DF_ArchiveRejectedInboxMessage_ArchivedAtUtc] DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT [PK_ArchiveRejectedInboxMessage] PRIMARY KEY ([Id])
);
CREATE INDEX [IX_ArchiveRejectedInboxMessage_EventId] ON [archive].[RejectedInboxMessage] ([EventId]);";

        private const string CreateRejectedView = @"
CREATE VIEW [dbo].[vw_RejectedInboxMessage] AS
SELECT
    r.[Id],
    r.[EventId],
    r.[AnnuityId],
    r.[RejectionReasonCode] AS [Reason],
    r.[RejectionDetail] AS [Detail],
    r.[ReceivedAtUtc],
    r.[RejectedAtUtc],
    r.[ProcessingAttempts],
    r.[Topic],
    r.[Partition],
    r.[Offset],
    r.[Payload]
FROM [dbo].[RejectedInboxMessage] r;";

        // Rows rejected before this migration: one statement, so each row is moved exactly once.
        private const string MoveExistingRejectedRows = @"
DELETE FROM [dbo].[InboxMessage]
OUTPUT DELETED.[Id], DELETED.[EventId], DELETED.[Topic], DELETED.[Partition], DELETED.[Offset], DELETED.[Payload], NULL,
       DELETED.[RejectionReasonCode], ISNULL(DELETED.[RejectionDetail], N''), DELETED.[ProcessingAttempts],
       DELETED.[ReceivedAtUtc], ISNULL(DELETED.[ProcessedAtUtc], DELETED.[ReceivedAtUtc])
INTO [dbo].[RejectedInboxMessage] ([Id], [EventId], [Topic], [Partition], [Offset], [Payload], [AnnuityId],
       [RejectionReasonCode], [RejectionDetail], [ProcessingAttempts], [ReceivedAtUtc], [RejectedAtUtc])
WHERE [StatusId] = 3 AND [RejectionReasonCode] IS NOT NULL;";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RejectedInboxMessage",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Topic = table.Column<string>(type: "varchar(200)", nullable: false),
                    Partition = table.Column<int>(type: "int", nullable: false),
                    Offset = table.Column<long>(type: "bigint", nullable: false),
                    Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AnnuityId = table.Column<string>(type: "varchar(50)", nullable: true),
                    RejectionReasonCode = table.Column<string>(type: "varchar(50)", nullable: false),
                    RejectionDetail = table.Column<string>(type: "nvarchar(500)", nullable: false),
                    ProcessingAttempts = table.Column<int>(type: "int", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    RejectedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RejectedInboxMessage", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RejectedInboxMessage_RejectedAtUtc",
                schema: "dbo",
                table: "RejectedInboxMessage",
                column: "RejectedAtUtc");

            migrationBuilder.CreateIndex(
                name: "UX_RejectedInboxMessage_EventId",
                schema: "dbo",
                table: "RejectedInboxMessage",
                column: "EventId",
                unique: true,
                filter: "[EventId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_RejectedInboxMessage_Topic_Partition_Offset",
                schema: "dbo",
                table: "RejectedInboxMessage",
                columns: new[] { "Topic", "Partition", "Offset" },
                unique: true);

            migrationBuilder.Sql(CreateArchiveRejected);
            migrationBuilder.Sql(CreateRejectedView);
            migrationBuilder.Sql(MoveExistingRejectedRows);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS [dbo].[vw_RejectedInboxMessage];");
            migrationBuilder.Sql("DROP TABLE IF EXISTS [archive].[RejectedInboxMessage];");

            migrationBuilder.DropTable(
                name: "RejectedInboxMessage",
                schema: "dbo");
        }
    }
}
