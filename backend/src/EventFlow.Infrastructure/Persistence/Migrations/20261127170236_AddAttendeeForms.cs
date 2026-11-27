using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttendeeForms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AttendeeForms",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Mode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ConcurrencyStamp = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendeeForms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AttendeeForms_Events_EventId",
                        column: x => x.EventId,
                        principalSchema: "catalog",
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AttendeeQuestions",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FormId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Label = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    HelpText = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    IsRequired = table.Column<bool>(type: "bit", nullable: false),
                    Options = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    MinValue = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    MaxValue = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsRetired = table.Column<bool>(type: "bit", nullable: false),
                    AttendeeFormId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendeeQuestions", x => x.Id);
                    table.CheckConstraint("CK_AttendeeQuestions_Range", "[MinValue] IS NULL OR [MaxValue] IS NULL OR [MinValue] <= [MaxValue]");
                    table.ForeignKey(
                        name: "FK_AttendeeQuestions_AttendeeForms_AttendeeFormId",
                        column: x => x.AttendeeFormId,
                        principalSchema: "catalog",
                        principalTable: "AttendeeForms",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AttendeeQuestions_AttendeeForms_FormId",
                        column: x => x.FormId,
                        principalSchema: "catalog",
                        principalTable: "AttendeeForms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AttendeeAnswers",
                schema: "bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttendeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuestionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuestionLabel = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Value = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendeeAnswers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AttendeeAnswers_AttendeeQuestions_QuestionId",
                        column: x => x.QuestionId,
                        principalSchema: "catalog",
                        principalTable: "AttendeeQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendeeAnswers_Attendees_AttendeeId",
                        column: x => x.AttendeeId,
                        principalSchema: "bookings",
                        principalTable: "Attendees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AttendeeAnswers_AttendeeId_QuestionId",
                schema: "bookings",
                table: "AttendeeAnswers",
                columns: new[] { "AttendeeId", "QuestionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttendeeAnswers_QuestionId",
                schema: "bookings",
                table: "AttendeeAnswers",
                column: "QuestionId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendeeForms_EventId",
                schema: "catalog",
                table: "AttendeeForms",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttendeeQuestions_AttendeeFormId",
                schema: "catalog",
                table: "AttendeeQuestions",
                column: "AttendeeFormId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendeeQuestions_FormId_SortOrder",
                schema: "catalog",
                table: "AttendeeQuestions",
                columns: new[] { "FormId", "SortOrder" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttendeeAnswers",
                schema: "bookings");

            migrationBuilder.DropTable(
                name: "AttendeeQuestions",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "AttendeeForms",
                schema: "catalog");
        }
    }
}
