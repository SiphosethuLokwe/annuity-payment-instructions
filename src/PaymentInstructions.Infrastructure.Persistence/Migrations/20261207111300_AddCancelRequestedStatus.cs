using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PaymentInstructions.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCancelRequestedStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentInstruction_Due",
                schema: "dbo",
                table: "PaymentInstruction");

            migrationBuilder.InsertData(
                schema: "dbo",
                table: "PaymentInstructionStatus",
                columns: new[] { "Id", "Name" },
                values: new object[] { (byte)8, "CancelRequested" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentInstruction_Due",
                schema: "dbo",
                table: "PaymentInstruction",
                columns: new[] { "StatusId", "NextAttemptAtUtc" },
                filter: "[StatusId] IN (1, 2, 3, 8)")
                .Annotation("SqlServer:Include", new[] { "LeaseExpiresAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentInstruction_Due",
                schema: "dbo",
                table: "PaymentInstruction");

            migrationBuilder.DeleteData(
                schema: "dbo",
                table: "PaymentInstructionStatus",
                keyColumn: "Id",
                keyValue: (byte)8);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentInstruction_Due",
                schema: "dbo",
                table: "PaymentInstruction",
                columns: new[] { "StatusId", "NextAttemptAtUtc" },
                filter: "[StatusId] IN (1, 2, 3)")
                .Annotation("SqlServer:Include", new[] { "LeaseExpiresAtUtc" });
        }
    }
}
