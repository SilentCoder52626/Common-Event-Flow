using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryCountersAndLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ConfirmedQuantity",
                schema: "inventory",
                table: "TicketTypes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ReservedQuantity",
                schema: "inventory",
                table: "TicketTypes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ConfirmedQuantity",
                schema: "inventory",
                table: "EventSlots",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ReservedQuantity",
                schema: "inventory",
                table: "EventSlots",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ConfirmedQuantity",
                schema: "catalog",
                table: "Events",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ReservedQuantity",
                schema: "catalog",
                table: "Events",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "InventoryLedger",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Scope = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    TicketTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EventSlotId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Movement = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    ReferenceId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryLedger", x => x.Id);
                    table.CheckConstraint("CK_InventoryLedger_QuantityPositive", "[Quantity] > 0");
                    table.CheckConstraint("CK_InventoryLedger_ScopeMatchesItem", "([Scope] = 'Event' AND [TicketTypeId] IS NULL AND [EventSlotId] IS NULL) OR ([Scope] = 'TicketType' AND [TicketTypeId] IS NOT NULL AND [EventSlotId] IS NULL) OR ([Scope] = 'Slot' AND [EventSlotId] IS NOT NULL AND [TicketTypeId] IS NULL)");
                    table.ForeignKey(
                        name: "FK_InventoryLedger_EventSlots_EventSlotId",
                        column: x => x.EventSlotId,
                        principalSchema: "inventory",
                        principalTable: "EventSlots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InventoryLedger_Events_EventId",
                        column: x => x.EventId,
                        principalSchema: "catalog",
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InventoryLedger_TicketTypes_TicketTypeId",
                        column: x => x.TicketTypeId,
                        principalSchema: "inventory",
                        principalTable: "TicketTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_TicketTypes_CountersNotNegative",
                schema: "inventory",
                table: "TicketTypes",
                sql: "[ReservedQuantity] >= 0 AND [ConfirmedQuantity] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TicketTypes_NoOversell",
                schema: "inventory",
                table: "TicketTypes",
                sql: "[ReservedQuantity] + [ConfirmedQuantity] <= [AllocatedQuantity]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EventSlots_CountersNotNegative",
                schema: "inventory",
                table: "EventSlots",
                sql: "[ReservedQuantity] >= 0 AND [ConfirmedQuantity] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EventSlots_NoOversell",
                schema: "inventory",
                table: "EventSlots",
                sql: "[ReservedQuantity] + [ConfirmedQuantity] <= [Capacity]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Events_CountersNotNegative",
                schema: "catalog",
                table: "Events",
                sql: "[ReservedQuantity] >= 0 AND [ConfirmedQuantity] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Events_NoOversell",
                schema: "catalog",
                table: "Events",
                sql: "[Capacity] IS NULL OR [ReservedQuantity] + [ConfirmedQuantity] <= [Capacity]");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryLedger_BookingId",
                schema: "inventory",
                table: "InventoryLedger",
                column: "BookingId",
                filter: "[BookingId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryLedger_EventId_CreatedAtUtc",
                schema: "inventory",
                table: "InventoryLedger",
                columns: new[] { "EventId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryLedger_EventSlotId",
                schema: "inventory",
                table: "InventoryLedger",
                column: "EventSlotId",
                filter: "[EventSlotId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryLedger_TicketTypeId",
                schema: "inventory",
                table: "InventoryLedger",
                column: "TicketTypeId",
                filter: "[TicketTypeId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InventoryLedger",
                schema: "inventory");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TicketTypes_CountersNotNegative",
                schema: "inventory",
                table: "TicketTypes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TicketTypes_NoOversell",
                schema: "inventory",
                table: "TicketTypes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EventSlots_CountersNotNegative",
                schema: "inventory",
                table: "EventSlots");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EventSlots_NoOversell",
                schema: "inventory",
                table: "EventSlots");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Events_CountersNotNegative",
                schema: "catalog",
                table: "Events");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Events_NoOversell",
                schema: "catalog",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "ConfirmedQuantity",
                schema: "inventory",
                table: "TicketTypes");

            migrationBuilder.DropColumn(
                name: "ReservedQuantity",
                schema: "inventory",
                table: "TicketTypes");

            migrationBuilder.DropColumn(
                name: "ConfirmedQuantity",
                schema: "inventory",
                table: "EventSlots");

            migrationBuilder.DropColumn(
                name: "ReservedQuantity",
                schema: "inventory",
                table: "EventSlots");

            migrationBuilder.DropColumn(
                name: "ConfirmedQuantity",
                schema: "catalog",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "ReservedQuantity",
                schema: "catalog",
                table: "Events");
        }
    }
}
