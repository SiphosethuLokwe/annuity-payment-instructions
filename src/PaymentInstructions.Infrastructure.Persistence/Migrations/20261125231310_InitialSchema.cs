using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PaymentInstructions.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateSequence(
                name: "PaymentReferenceSequence",
                schema: "dbo",
                startValue: 12345L);

            migrationBuilder.CreateTable(
                name: "InboxMessageStatus",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<byte>(type: "tinyint", nullable: false),
                    Name = table.Column<string>(type: "varchar(20)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InboxMessageStatus", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OutboxMessage",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Topic = table.Column<string>(type: "varchar(200)", nullable: false),
                    MessageKey = table.Column<string>(type: "varchar(100)", nullable: false),
                    EventType = table.Column<string>(type: "varchar(100)", nullable: false),
                    Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    PublishAttempts = table.Column<int>(type: "int", nullable: false),
                    LastError = table.Column<string>(type: "nvarchar(500)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxMessage", x => x.Id);
                    table.CheckConstraint("CK_OutboxMessage_PayloadIsJson", "ISJSON([Payload]) = 1");
                });

            migrationBuilder.CreateTable(
                name: "PaymentInstructionStatus",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<byte>(type: "tinyint", nullable: false),
                    Name = table.Column<string>(type: "varchar(20)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentInstructionStatus", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "InboxMessage",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Topic = table.Column<string>(type: "varchar(200)", nullable: false),
                    Partition = table.Column<int>(type: "int", nullable: false),
                    Offset = table.Column<long>(type: "bigint", nullable: false),
                    Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    StatusId = table.Column<byte>(type: "tinyint", nullable: false),
                    RejectionReasonCode = table.Column<string>(type: "varchar(50)", nullable: true),
                    RejectionDetail = table.Column<string>(type: "nvarchar(500)", nullable: true),
                    LastErrorCode = table.Column<string>(type: "varchar(100)", nullable: true),
                    ProcessingAttempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    ProcessedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    PaymentInstructionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InboxMessage", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InboxMessage_InboxMessageStatus",
                        column: x => x.StatusId,
                        principalSchema: "dbo",
                        principalTable: "InboxMessageStatus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaymentInstruction",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reference = table.Column<string>(type: "varchar(20)", nullable: false),
                    SourceEventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AnnuityId = table.Column<string>(type: "varchar(50)", nullable: false),
                    ClientId = table.Column<string>(type: "varchar(50)", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Currency = table.Column<string>(type: "char(3)", nullable: false),
                    Frequency = table.Column<string>(type: "varchar(10)", nullable: false),
                    PaymentDay = table.Column<byte>(type: "tinyint", nullable: false),
                    BankAccountId = table.Column<string>(type: "varchar(50)", nullable: false),
                    StatusId = table.Column<byte>(type: "tinyint", nullable: false),
                    StatusVersion = table.Column<int>(type: "int", nullable: false),
                    SubmissionAttempts = table.Column<int>(type: "int", nullable: false),
                    ReconciliationAttempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    LeaseExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    ExternalPaymentId = table.Column<string>(type: "varchar(100)", nullable: true),
                    LastErrorCode = table.Column<string>(type: "varchar(100)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentInstruction", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentInstruction_PaymentInstructionStatus",
                        column: x => x.StatusId,
                        principalSchema: "dbo",
                        principalTable: "PaymentInstructionStatus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaymentInstructionAudit",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentInstructionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromStatusId = table.Column<byte>(type: "tinyint", nullable: true),
                    ToStatusId = table.Column<byte>(type: "tinyint", nullable: false),
                    StatusVersion = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(300)", nullable: false),
                    Actor = table.Column<string>(type: "varchar(100)", nullable: false),
                    TraceId = table.Column<string>(type: "varchar(32)", nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentInstructionAudit", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentInstructionAudit_PaymentInstruction",
                        column: x => x.PaymentInstructionId,
                        principalSchema: "dbo",
                        principalTable: "PaymentInstruction",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentInstructionAudit_ToStatus",
                        column: x => x.ToStatusId,
                        principalSchema: "dbo",
                        principalTable: "PaymentInstructionStatus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "dbo",
                table: "InboxMessageStatus",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (byte)1, "Received" },
                    { (byte)2, "Processed" },
                    { (byte)3, "Rejected" },
                    { (byte)4, "Failed" }
                });

            migrationBuilder.InsertData(
                schema: "dbo",
                table: "PaymentInstructionStatus",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (byte)1, "Pending" },
                    { (byte)2, "Submitting" },
                    { (byte)3, "Unknown" },
                    { (byte)4, "Succeeded" },
                    { (byte)5, "Failed" },
                    { (byte)6, "ManualReview" },
                    { (byte)7, "Cancelled" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_InboxMessage_Archivable",
                schema: "dbo",
                table: "InboxMessage",
                column: "ProcessedAtUtc",
                filter: "[StatusId] IN (2, 3)");

            migrationBuilder.CreateIndex(
                name: "IX_InboxMessage_Due",
                schema: "dbo",
                table: "InboxMessage",
                column: "NextAttemptAtUtc",
                filter: "[StatusId] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_InboxMessage_StatusId",
                schema: "dbo",
                table: "InboxMessage",
                column: "StatusId");

            migrationBuilder.CreateIndex(
                name: "UX_InboxMessage_EventId",
                schema: "dbo",
                table: "InboxMessage",
                column: "EventId",
                unique: true,
                filter: "[EventId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_InboxMessage_Topic_Partition_Offset",
                schema: "dbo",
                table: "InboxMessage",
                columns: new[] { "Topic", "Partition", "Offset" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_InboxMessageStatus_Name",
                schema: "dbo",
                table: "InboxMessageStatus",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessage_Archivable",
                schema: "dbo",
                table: "OutboxMessage",
                column: "PublishedAtUtc",
                filter: "[PublishedAtUtc] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessage_Unpublished",
                schema: "dbo",
                table: "OutboxMessage",
                column: "Id",
                filter: "[PublishedAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_OutboxMessage_EventId",
                schema: "dbo",
                table: "OutboxMessage",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentInstruction_Due",
                schema: "dbo",
                table: "PaymentInstruction",
                columns: new[] { "StatusId", "NextAttemptAtUtc" },
                filter: "[StatusId] IN (1, 2, 3)")
                .Annotation("SqlServer:Include", new[] { "LeaseExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_PaymentInstruction_ActivePerAnnuity",
                schema: "dbo",
                table: "PaymentInstruction",
                column: "AnnuityId",
                unique: true,
                filter: "[StatusId] <> 5 AND [StatusId] <> 7");

            migrationBuilder.CreateIndex(
                name: "UX_PaymentInstruction_Reference",
                schema: "dbo",
                table: "PaymentInstruction",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_PaymentInstruction_SourceEventId",
                schema: "dbo",
                table: "PaymentInstruction",
                column: "SourceEventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentInstructionAudit_ToStatusId",
                schema: "dbo",
                table: "PaymentInstructionAudit",
                column: "ToStatusId");

            migrationBuilder.CreateIndex(
                name: "UX_PaymentInstructionAudit_PaymentInstructionId_StatusVersion",
                schema: "dbo",
                table: "PaymentInstructionAudit",
                columns: new[] { "PaymentInstructionId", "StatusVersion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_PaymentInstructionStatus_Name",
                schema: "dbo",
                table: "PaymentInstructionStatus",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InboxMessage",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "OutboxMessage",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "PaymentInstructionAudit",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "InboxMessageStatus",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "PaymentInstruction",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "PaymentInstructionStatus",
                schema: "dbo");

            migrationBuilder.DropSequence(
                name: "PaymentReferenceSequence",
                schema: "dbo");
        }
    }
}
