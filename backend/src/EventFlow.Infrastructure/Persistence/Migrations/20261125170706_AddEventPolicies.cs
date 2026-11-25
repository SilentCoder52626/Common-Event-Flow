using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEventPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EventPolicies",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    AttendeeCancellationAllowed = table.Column<bool>(type: "bit", nullable: false),
                    CancellationDeadlineHours = table.Column<int>(type: "int", nullable: true),
                    RefundPercent = table.Column<int>(type: "int", nullable: false),
                    OrganizerMayCancelBookings = table.Column<bool>(type: "bit", nullable: false),
                    ReleaseInventoryOnCancellation = table.Column<bool>(type: "bit", nullable: false),
                    Terms = table.Column<string>(type: "nvarchar(max)", maxLength: 5000, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventPolicies", x => x.Id);
                    table.CheckConstraint("CK_EventPolicies_RefundPercent", "[RefundPercent] BETWEEN 0 AND 100");
                    table.CheckConstraint("CK_EventPolicies_Version", "[Version] >= 1");
                    table.ForeignKey(
                        name: "FK_EventPolicies_Events_EventId",
                        column: x => x.EventId,
                        principalSchema: "catalog",
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EventPolicies_EventId_Version",
                schema: "catalog",
                table: "EventPolicies",
                columns: new[] { "EventId", "Version" },
                unique: true);

            // Every event has a policy: give events created before this migration the default
            // version 1 (cancel until 24 h before, full refund), matching EventPolicy.CreateDefault.
            migrationBuilder.Sql(@"
INSERT INTO [catalog].[EventPolicies]
    (Id, EventId, Version, AttendeeCancellationAllowed, CancellationDeadlineHours, RefundPercent,
     OrganizerMayCancelBookings, ReleaseInventoryOnCancellation, Terms, CreatedAtUtc)
SELECT NEWID(), e.Id, 1, 1, 24, 100, 1, 1, NULL, SYSDATETIMEOFFSET()
FROM [catalog].[Events] e
WHERE NOT EXISTS (SELECT 1 FROM [catalog].[EventPolicies] p WHERE p.EventId = e.Id);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EventPolicies",
                schema: "catalog");
        }
    }
}
