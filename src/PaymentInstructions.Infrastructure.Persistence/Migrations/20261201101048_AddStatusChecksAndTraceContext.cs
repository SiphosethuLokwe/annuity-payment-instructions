using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PaymentInstructions.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Adds the <c>PaymentInstructionStatusCheck</c> table (one row per inconclusive status check) with an SSMS view, and
    /// a <c>TraceParent</c> column on the working and archive tables, so background work joins the trace of the
    /// activation that started it.
    /// </summary>
    public partial class AddStatusChecksAndTraceContext : Migration
    {
        private const string AddArchiveTraceParent = @"
ALTER TABLE [archive].[InboxMessage] ADD [TraceParent] varchar(55) NULL;
ALTER TABLE [archive].[OutboxMessage] ADD [TraceParent] varchar(55) NULL;";

        private const string CreateStatusCheckView = @"
CREATE VIEW [dbo].[vw_PaymentInstructionStatusCheck] AS
SELECT
    pi.[Reference],
    c.[Attempt],
    c.[OutcomeCode],
    c.[Actor],
    c.[TraceId],
    c.[CheckedAtUtc],
    c.[PaymentInstructionId]
FROM [dbo].[PaymentInstructionStatusCheck] c
INNER JOIN [dbo].[PaymentInstruction] pi ON pi.[Id] = c.[PaymentInstructionId];";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TraceParent",
                schema: "dbo",
                table: "PaymentInstruction",
                type: "varchar(55)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TraceParent",
                schema: "dbo",
                table: "OutboxMessage",
                type: "varchar(55)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TraceParent",
                schema: "dbo",
                table: "InboxMessage",
                type: "varchar(55)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PaymentInstructionStatusCheck",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentInstructionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attempt = table.Column<int>(type: "int", nullable: false),
                    OutcomeCode = table.Column<string>(type: "varchar(100)", nullable: false),
                    Actor = table.Column<string>(type: "varchar(100)", nullable: false),
                    TraceId = table.Column<string>(type: "varchar(32)", nullable: true),
                    CheckedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentInstructionStatusCheck", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentInstructionStatusCheck_PaymentInstruction",
                        column: x => x.PaymentInstructionId,
                        principalSchema: "dbo",
                        principalTable: "PaymentInstruction",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentInstructionStatusCheck_PaymentInstructionId_CheckedAtUtc",
                schema: "dbo",
                table: "PaymentInstructionStatusCheck",
                columns: new[] { "PaymentInstructionId", "CheckedAtUtc" });

            migrationBuilder.Sql(AddArchiveTraceParent);
            migrationBuilder.Sql(CreateStatusCheckView);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS [dbo].[vw_PaymentInstructionStatusCheck];");
            migrationBuilder.Sql("ALTER TABLE [archive].[OutboxMessage] DROP COLUMN [TraceParent];");
            migrationBuilder.Sql("ALTER TABLE [archive].[InboxMessage] DROP COLUMN [TraceParent];");

            migrationBuilder.DropTable(
                name: "PaymentInstructionStatusCheck",
                schema: "dbo");

            migrationBuilder.DropColumn(
                name: "TraceParent",
                schema: "dbo",
                table: "PaymentInstruction");

            migrationBuilder.DropColumn(
                name: "TraceParent",
                schema: "dbo",
                table: "OutboxMessage");

            migrationBuilder.DropColumn(
                name: "TraceParent",
                schema: "dbo",
                table: "InboxMessage");
        }
    }
}
