using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace EventFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEventCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.CreateTable(
                name: "EventCategories",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    NormalizedName = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Slug = table.Column<string>(type: "varchar(70)", unicode: false, maxLength: 70, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventCategories", x => x.Id);
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "EventCategories",
                columns: new[] { "Id", "CreatedAtUtc", "CreatedByUserId", "Description", "IsActive", "Name", "NormalizedName", "Slug", "SortOrder", "UpdatedAtUtc", "UpdatedByUserId" },
                values: new object[,]
                {
                    { new Guid("0b6c1f0a-1d1e-4c51-9a01-000000000001"), new DateTimeOffset(new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Software, startups, AI, data and digital skills.", true, "Technology", "TECHNOLOGY", "technology", 10, null, null },
                    { new Guid("0b6c1f0a-1d1e-4c51-9a01-000000000002"), new DateTimeOffset(new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Entrepreneurship, finance, marketing and careers.", true, "Business & Professional", "BUSINESS & PROFESSIONAL", "business-professional", 20, null, null },
                    { new Guid("0b6c1f0a-1d1e-4c51-9a01-000000000003"), new DateTimeOffset(new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Courses, workshops, seminars and certifications.", true, "Education & Training", "EDUCATION & TRAINING", "education-training", 30, null, null },
                    { new Guid("0b6c1f0a-1d1e-4c51-9a01-000000000004"), new DateTimeOffset(new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Exhibitions, film, literature, heritage and festivals.", true, "Arts & Culture", "ARTS & CULTURE", "arts-culture", 40, null, null },
                    { new Guid("0b6c1f0a-1d1e-4c51-9a01-000000000005"), new DateTimeOffset(new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Concerts, theatre, dance and comedy.", true, "Music & Performance", "MUSIC & PERFORMANCE", "music-performance", 50, null, null },
                    { new Guid("0b6c1f0a-1d1e-4c51-9a01-000000000006"), new DateTimeOffset(new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Health talks, yoga, meditation and mental wellbeing.", true, "Health & Wellness", "HEALTH & WELLNESS", "health-wellness", 60, null, null },
                    { new Guid("0b6c1f0a-1d1e-4c51-9a01-000000000007"), new DateTimeOffset(new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Tournaments, runs, classes and outdoor fitness.", true, "Sports & Fitness", "SPORTS & FITNESS", "sports-fitness", 70, null, null },
                    { new Guid("0b6c1f0a-1d1e-4c51-9a01-000000000008"), new DateTimeOffset(new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Meetups, volunteering, networking and social causes.", true, "Community & Social", "COMMUNITY & SOCIAL", "community-social", 80, null, null },
                    { new Guid("0b6c1f0a-1d1e-4c51-9a01-000000000009"), new DateTimeOffset(new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Tastings, cooking classes and food festivals.", true, "Food & Drink", "FOOD & DRINK", "food-drink", 90, null, null },
                    { new Guid("0b6c1f0a-1d1e-4c51-9a01-00000000000a"), new DateTimeOffset(new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Treks, tours, camps and nature experiences.", true, "Travel & Outdoors", "TRAVEL & OUTDOORS", "travel-outdoors", 100, null, null },
                    { new Guid("0b6c1f0a-1d1e-4c51-9a01-00000000000b"), new DateTimeOffset(new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Events that do not fit another category.", true, "Other", "OTHER", "other", 1000, null, null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_EventCategories_IsActive_SortOrder",
                schema: "catalog",
                table: "EventCategories",
                columns: new[] { "IsActive", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_EventCategories_NormalizedName",
                schema: "catalog",
                table: "EventCategories",
                column: "NormalizedName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EventCategories_Slug",
                schema: "catalog",
                table: "EventCategories",
                column: "Slug",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EventCategories",
                schema: "catalog");
        }
    }
}
