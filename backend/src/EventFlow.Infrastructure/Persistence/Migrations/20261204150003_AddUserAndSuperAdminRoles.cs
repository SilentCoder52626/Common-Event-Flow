using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace EventFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserAndSuperAdminRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "identity",
                table: "Roles",
                columns: new[] { "Id", "ConcurrencyStamp", "Name", "NormalizedName" },
                values: new object[,]
                {
                    { new Guid("7d3c3f0e-5a4b-4f7e-9a1d-2f6b8c9e0a02"), "b4c1b6f3-6a0e-4d6f-8f0e-user-role-v1", "User", "USER" },
                    { new Guid("7d3c3f0e-5a4b-4f7e-9a1d-2f6b8c9e0a03"), "b4c1b6f3-6a0e-4d6f-8f0e-superadmin-role-v1", "SuperAdmin", "SUPERADMIN" }
                });

            // Every account has exactly one role from now on: those with none so far are regular users.
            migrationBuilder.Sql(
                "INSERT INTO [identity].[UserRoles] ([UserId], [RoleId]) " +
                "SELECT u.[Id], '7d3c3f0e-5a4b-4f7e-9a1d-2f6b8c9e0a02' FROM [identity].[Users] u " +
                "WHERE NOT EXISTS (SELECT 1 FROM [identity].[UserRoles] ur WHERE ur.[UserId] = u.[Id]);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "identity",
                table: "Roles",
                keyColumn: "Id",
                keyValue: new Guid("7d3c3f0e-5a4b-4f7e-9a1d-2f6b8c9e0a02"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "Roles",
                keyColumn: "Id",
                keyValue: new Guid("7d3c3f0e-5a4b-4f7e-9a1d-2f6b8c9e0a03"));
        }
    }
}
