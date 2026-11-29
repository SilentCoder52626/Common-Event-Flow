using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttendeePosition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Attendees_BookingId",
                schema: "bookings",
                table: "Attendees");

            migrationBuilder.AddColumn<int>(
                name: "Position",
                schema: "bookings",
                table: "Attendees",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_Attendees_BookingId_Position",
                schema: "bookings",
                table: "Attendees",
                columns: new[] { "BookingId", "Position" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Attendees_BookingId_Position",
                schema: "bookings",
                table: "Attendees");

            migrationBuilder.DropColumn(
                name: "Position",
                schema: "bookings",
                table: "Attendees");

            migrationBuilder.CreateIndex(
                name: "IX_Attendees_BookingId",
                schema: "bookings",
                table: "Attendees",
                column: "BookingId");
        }
    }
}
