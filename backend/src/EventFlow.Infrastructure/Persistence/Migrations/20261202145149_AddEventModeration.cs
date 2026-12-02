using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEventModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ModeratedAtUtc",
                schema: "catalog",
                table: "Events",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Moderation",
                schema: "catalog",
                table: "Events",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "None"); // existing events are not moderated

            migrationBuilder.AddColumn<string>(
                name: "ModerationReason",
                schema: "catalog",
                table: "Events",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ModeratedAtUtc",
                schema: "catalog",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "Moderation",
                schema: "catalog",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "ModerationReason",
                schema: "catalog",
                table: "Events");
        }
    }
}
