using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentLastChecked : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Payments_Unsettled",
                schema: "payments",
                table: "Payments");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastCheckedAtUtc",
                schema: "payments",
                table: "Payments",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payments_Unsettled",
                schema: "payments",
                table: "Payments",
                columns: new[] { "LastCheckedAtUtc", "CreatedAtUtc" },
                filter: "[Status] IN ('Pending', 'VerificationFailed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Payments_Unsettled",
                schema: "payments",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "LastCheckedAtUtc",
                schema: "payments",
                table: "Payments");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_Unsettled",
                schema: "payments",
                table: "Payments",
                column: "CreatedAtUtc",
                filter: "[Status] IN ('Pending', 'VerificationFailed')");
        }
    }
}
