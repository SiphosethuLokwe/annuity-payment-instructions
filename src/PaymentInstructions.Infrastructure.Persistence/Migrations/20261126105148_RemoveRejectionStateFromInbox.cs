using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PaymentInstructions.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Rejected messages already leave the inbox for RejectedInboxMessage, so the inbox no longer needs a Rejected
    /// status or rejection columns: it holds Received, Processed and Failed rows only. Rejected rows the nightly job
    /// archived before the move get the same treatment in the archive, so both archive tables match their working tables.
    /// </summary>
    public partial class RemoveRejectionStateFromInbox : Migration
    {
        // Each row moved exactly once (one statement); the original archive time is kept.
        private const string MoveArchivedRejectedRows = @"
DELETE FROM [archive].[InboxMessage]
OUTPUT DELETED.[Id], DELETED.[EventId], DELETED.[Topic], DELETED.[Partition], DELETED.[Offset], DELETED.[Payload], NULL,
       DELETED.[RejectionReasonCode], ISNULL(DELETED.[RejectionDetail], N''), DELETED.[ProcessingAttempts],
       DELETED.[ReceivedAtUtc], ISNULL(DELETED.[ProcessedAtUtc], DELETED.[ReceivedAtUtc]), DELETED.[ArchivedAtUtc]
INTO [archive].[RejectedInboxMessage] ([Id], [EventId], [Topic], [Partition], [Offset], [Payload], [AnnuityId],
       [RejectionReasonCode], [RejectionDetail], [ProcessingAttempts], [ReceivedAtUtc], [RejectedAtUtc], [ArchivedAtUtc])
WHERE [StatusId] = 3 AND [RejectionReasonCode] IS NOT NULL;";

        private const string DropArchiveRejectionColumns =
            "ALTER TABLE [archive].[InboxMessage] DROP COLUMN [RejectionReasonCode], [RejectionDetail];";

        private const string AddArchiveRejectionColumns =
            "ALTER TABLE [archive].[InboxMessage] ADD [RejectionReasonCode] varchar(50) NULL, [RejectionDetail] nvarchar(500) NULL;";

        private const string DropInboxView = "DROP VIEW IF EXISTS [dbo].[vw_InboxMessage];";

        private const string CreateInboxView = @"
CREATE VIEW [dbo].[vw_InboxMessage] AS
SELECT
    m.[Id],
    m.[EventId],
    s.[Name] AS [Status],
    m.[LastErrorCode],
    m.[ProcessingAttempts],
    m.[NextAttemptAtUtc],
    m.[ReceivedAtUtc],
    m.[ProcessedAtUtc],
    m.[PaymentInstructionId],
    m.[Topic],
    m.[Partition],
    m.[Offset],
    m.[Payload]
FROM [dbo].[InboxMessage] m
INNER JOIN [dbo].[InboxMessageStatus] s ON s.[Id] = m.[StatusId];";

        private const string CreatePreviousInboxView = @"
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

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DropInboxView);
            migrationBuilder.Sql(MoveArchivedRejectedRows);
            migrationBuilder.Sql(DropArchiveRejectionColumns);

            migrationBuilder.DropIndex(
                name: "IX_InboxMessage_Archivable",
                schema: "dbo",
                table: "InboxMessage");

            // Fails if any inbox row is still Rejected (the foreign key), which is the safe outcome.
            migrationBuilder.DeleteData(
                schema: "dbo",
                table: "InboxMessageStatus",
                keyColumn: "Id",
                keyValue: (byte)3);

            migrationBuilder.DropColumn(
                name: "RejectionDetail",
                schema: "dbo",
                table: "InboxMessage");

            migrationBuilder.DropColumn(
                name: "RejectionReasonCode",
                schema: "dbo",
                table: "InboxMessage");

            migrationBuilder.CreateIndex(
                name: "IX_InboxMessage_Archivable",
                schema: "dbo",
                table: "InboxMessage",
                column: "ProcessedAtUtc",
                filter: "[StatusId] = 2");

            migrationBuilder.Sql(CreateInboxView);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DropInboxView);

            migrationBuilder.DropIndex(
                name: "IX_InboxMessage_Archivable",
                schema: "dbo",
                table: "InboxMessage");

            migrationBuilder.AddColumn<string>(
                name: "RejectionDetail",
                schema: "dbo",
                table: "InboxMessage",
                type: "nvarchar(500)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReasonCode",
                schema: "dbo",
                table: "InboxMessage",
                type: "varchar(50)",
                nullable: true);

            migrationBuilder.InsertData(
                schema: "dbo",
                table: "InboxMessageStatus",
                columns: new[] { "Id", "Name" },
                values: new object[] { (byte)3, "Rejected" });

            migrationBuilder.CreateIndex(
                name: "IX_InboxMessage_Archivable",
                schema: "dbo",
                table: "InboxMessage",
                column: "ProcessedAtUtc",
                filter: "[StatusId] IN (2, 3)");

            migrationBuilder.Sql(AddArchiveRejectionColumns);
            migrationBuilder.Sql(CreatePreviousInboxView);
        }
    }
}
